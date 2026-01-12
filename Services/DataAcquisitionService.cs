using Microsoft.Data.Sqlite;
using Prism.Mvvm;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows.Media.Converters;
using RAM100_PRISM_2.Events;
using Prism.Events;

namespace RAM100_PRISM_2.Services
{
    public class AccelerationData : EventArgs
    {
        public DateTime Timestamp { get; set; }
        public long CaptureIndex { get; set; }
        public double Frequency { get; set; }
        public double Intensity { get; set; }
        public double AccelerationValue { get; set; }
    }

    public interface IDataAcquisitionService : INotifyPropertyChanged
    {
        event EventHandler<AccelerationData> DataReceived;
        bool IsConnected { get; }
        string ConnectionStatus { get; }
        bool IsRecording { get; }
        double CurrentFrequency { get; set; }
        double CurrentIntensity { get; set; }
        void StartSystem();
        void StopSystem();
        void StartRecording();
        void StopRecording();

        int SaveInterval { get; set; }
        int DisplayInterval { get; set; }
    }

    public class DataAcquisitionService : BindableBase, IDataAcquisitionService, IDisposable
    {
        public event EventHandler<AccelerationData> DataReceived;
        private readonly IEventAggregator _eventAggregator; // 【新增】事件聚合器


        // --- 数据量调节配置 ---
        // 1: 全量保存; 10: 每10个点保存1个 (1000Hz变100Hz); 0: 不保存
        private int _saveInterval = 10;
        public int SaveInterval { get => _saveInterval; set => _saveInterval = value; }

        private int _displayInterval = 10;
        public int DisplayInterval
        {
            get => _displayInterval;
            set => SetProperty(ref _displayInterval, value);
        }


        // TCP 字段
        private TcpListener _tcpListener;
        private TcpClient _clientSocket;
        private NetworkStream _networkStream;
        private Task acquistionTask;
        private readonly List<byte> _tcpBuffer = new List<byte>(8192);
        private const int FRAME_SIZE = 1032;

        // 1. ADC 配置命令 (17字节：16字节内容 + 1字节校验)
        private readonly byte[] _configCmdTemplate = {
            0x55, 0xEE, 0x80, 0x0E, 0x10, 0x01, 0x81,
            0x00, 0x00, 0x00, 0x00, // 采样范围
            0x01,                   // 参考
            0x01,                   // 深度
            0x00, 0x20, 0x00,       // 采样频率 (历史文件固定为 0x20)
            0x00                    // 通道
            };

        // 2. 开始采样命令
        private readonly byte[] _samplingStartCmd = { 0x55, 0xEE, 0x00, 0x05, 0x10, 0x01, 0x24, 0x10, 0x8D };

        // 3. 停止采样命令
        private readonly byte[] _samplingStopCmd = { 0x55, 0xEE, 0x80, 0x09, 0x10, 0x01, 0x24, 0x33, 0x00, 0x00, 0x00, 0x00, 0x34 };

        // 4. 配置成功预期的返回码
        private readonly byte[] _configSuccessResponse = { 0x55, 0xEE, 0x00, 0x05, 0x10, 0x01, 0x81, 0x22, 0xFC };

        // 异步任务管理
        private CancellationTokenSource _cts;
        private CancellationTokenSource cancellationTokenSource;
        private Task _runTask;
        private Task _persistenceTask;
        private long _captureIndex = 0;

        // 高性能异步队列 (生产者-消费者)
        private readonly Channel<AccelerationData> _dataChannel = Channel.CreateUnbounded<AccelerationData>();

        // 持久化字段
        private SqliteConnection _dbConn;
        
        private string _currentLogFilePath;
        private readonly object _dbLock = new object();
        private readonly string _dbPath;

        private StreamWriter debugLogWriter;
        private string debugLogPath;
        private readonly object debugLogLock = new object();

        // 状态属性
        private string _connectionStatus = "未连接";
        public string ConnectionStatus { get => _connectionStatus; private set => SetProperty(ref _connectionStatus, value); }

        private bool _isRecording = false;
        public bool IsRecording { get => _isRecording; private set => SetProperty(ref _isRecording, value); }

        public bool IsConnected => _clientSocket != null && _clientSocket.Connected;
        

        public double CurrentFrequency { get; set; } = 60;
        public double CurrentIntensity { get; set; } = 1;
        

        

        private void InitializeDebugLog()
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DebugLogs");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            debugLogPath = Path.Combine(dir, $"AcqDebug_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            debugLogWriter = new StreamWriter(debugLogPath, true, Encoding.UTF8) { AutoFlush = true };
            WriteDebugLog("=== 数据采集服务初始化 ===");
        }

        private void WriteDebugLog(string message)
        {
            string msg = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";
            System.Diagnostics.Debug.WriteLine(msg);
            lock (debugLogLock) { debugLogWriter?.WriteLine(msg); }
        }


        public DataAcquisitionService(IEventAggregator eventAggregator)
        {
            _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));

            // 订阅录制状态事件（核心修复）
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Subscribe(OnRecordingStateChanged);

            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            // 获取当前日期，格式为 20231027
            string dateSuffix = DateTime.Now.ToString("yyyyMMdd");
            _dbPath = Path.Combine(folder, $"AccelerationData_{dateSuffix}.db");

            InitDatabase();
            // 启动后台持久化消费者
            _persistenceTask = Task.Run(() => PersistenceConsumerAsync());

            InitializeDebugLog();
            WriteDebugLog($"[服务启动] 已订阅录制事件，数据库: {_dbPath}");

        }

        #region 公开控制方法

        public void StartSystem()
        {
            if (_runTask != null && !_runTask.IsCompleted) return;
            WriteDebugLog("执行 StartSystem...");
            _cts = new CancellationTokenSource();
            _runTask = Task.Run(() => ListenAsync(_cts.Token));
        }

        public void StopSystem()
        {
            _cts?.Cancel();
            _tcpListener?.Stop();
            // 注意：不建议在 UI 线程使用 .Wait()，这里仅作示意。
            // 建议在 ViewModel 中使用 await 异步停止。
        }

        

        // 【修改】增加日志
        public void StartRecording()
        {
            string fileName = $"Log_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
            _currentLogFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", fileName);
            _captureIndex = 0;
            IsRecording = true;
            WriteDebugLog($"[录制开始] IsRecording=True, CSV: {fileName}");
        }

        // 【修改】增加日志
        public void StopRecording()
        {
            WriteDebugLog($"[录制停止] IsRecording=False");
            IsRecording = false;
        }

        #endregion

        #region 数据采集核心逻辑


        private void ParseBuffer()
        {
            const int FRAME_SIZE = 1032;
            lock (_tcpBuffer)
            {
                while (_tcpBuffer.Count >= FRAME_SIZE)
                {
                    // 1. 寻找包头
                    if (_tcpBuffer[0] == 0x55 && _tcpBuffer[1] == 0xEE)
                    {
                        // 2. [关键增强] 验证长度位（假设第3,4字节是长度）
                        // 历史代码逻辑中：dataLength = frame[2] << 8 | frame[3]
                        // 我们验证这两个字节是否指向一个合理的范围
                        int reportedLen = (_tcpBuffer[2] << 8) | _tcpBuffer[3];

                        // 如果长度位不符合 1032 附近（考虑到 -4 的偏移），说明这是数据区里的“伪包头”
                        if (reportedLen < 1000 || reportedLen > 1040)
                        {
                            _tcpBuffer.RemoveAt(0); // 抛弃这个错误的起始字节，继续找下一个
                            continue;
                        }

                        // 3. 确认为有效包
                        byte[] frame = new byte[FRAME_SIZE];
                        _tcpBuffer.CopyTo(0, frame, 0, FRAME_SIZE);
                        ProcessPacket(frame);
                        _tcpBuffer.RemoveRange(0, FRAME_SIZE);
                    }
                    else
                    {
                        // 不是包头，移除首字节继续找
                        _tcpBuffer.RemoveAt(0);
                    }
                }
            }
        }

        private void ProcessPacket(byte[] frame)
        {
            
            try
            {
                // --- 逻辑对齐历史文件 (accDataViewModel.cs) ---

                // 1. 计算长度
                Int16 dataLength = (Int16)(frame[2] << 8 | (frame[3] - 4));
                int channels = 4;
                int bitwidth = 2;

                Int32 max1 = 0;

                // 2. 遍历数据段提取最大绝对值
                // 历史文件逻辑：i < dataLength / 4 / 2，offset = 7 + i * 8
                for (int i = 0; i < dataLength / channels / bitwidth; i++)
                {
                    int offset = 7 + i * channels * bitwidth;
                    if (offset + 1 >= frame.Length) break;

                    // 历史文件使用 BitConverter.ToInt16 (这是小端序)
                    Int16 dataPoint = BitConverter.ToInt16(frame, offset);

                    if (max1 < Math.Abs(dataPoint))
                    {
                        max1 = Math.Abs(dataPoint);
                    }
                }

                // 3. 计算公式对齐历史文件
                // 历史公式: number = max1 * 4.0 / 0x8000 / 0.344 / 0.05
                // 注意：这里除以 0.05 而不是之前的 0.0204
                double accelerationValue = max1 * 4.0 / 32768.0 / 0.344 / 0.0204;

                // [新增防护] 如果数值异常巨大，记录详细 Buffer 并尝试重置缓存
                if (accelerationValue > 130 || accelerationValue < -5) // 设定一个阈值，例如100G
                {
                    WriteDebugLog($"[警报] 检测到异常示数: {accelerationValue}G，原始峰值: {max1}。疑似数据错位。");
                    WriteDebugLog($"[Buffer快照]: {BitConverter.ToString(frame.Take(20).ToArray())}");

                    // 发生严重错位时，清空当前缓冲区，强制重新寻找同步头
                    lock (_tcpBuffer) { _tcpBuffer.Clear(); }
                    return;
                }

                // --- 调试日志打印 (每100帧记录一次原始数值) ---
                if (_captureIndex % 100 == 0)
                {
                    // 抓取第一个数据点的字节作为参考
                    byte b7 = frame[7];
                    byte b8 = frame[8];
                    Int16 firstValue = BitConverter.ToInt16(frame, 7);

                    //WriteDebugLog($"[解析调试] 索引:{_captureIndex} | 第一点字节:[{b7:X2} {b8:X2}] | BitConv值:{firstValue} | 峰值Raw:{max1} | 最终计算G:{accelerationValue:F6}");
                }

                var data = new AccelerationData
                {
                    Timestamp = DateTime.Now,
                    CaptureIndex = _captureIndex,
                    Frequency = CurrentFrequency,
                    Intensity = CurrentIntensity,
                    AccelerationValue = accelerationValue
                };

                if (DisplayInterval > 0 && data.CaptureIndex % DisplayInterval == 0)
                {
                    // 这个事件触发了，ViewModel 里的 ChartBuffer 才会增加点，Plot 才会画新线
                    DataReceived?.Invoke(this, data);
                }

                if (IsRecording && data.CaptureIndex % SaveInterval == 0)
                {
                    bool success = _dataChannel.Writer.TryWrite(data);
                    WriteDebugLog($"[写入队列] Index={data.CaptureIndex}, Value={accelerationValue:F4}, Success={success}");

                }
                _captureIndex++;
            }
            catch (Exception ex)
            {
                WriteDebugLog($"ProcessFrame 解析错误: {ex.Message}");
            }
        }

        private async Task ListenAsync(CancellationToken token)
        {
            try
            {
                // --- 第一步：建立连接 ---
                _tcpListener = new TcpListener(IPAddress.Any, 8234);
                _tcpListener.Start();
                ConnectionStatus = "等待连接...";

                using (token.Register(() => _tcpListener.Stop()))
                {
                    _clientSocket = await _tcpListener.AcceptTcpClientAsync();
                    _networkStream = _clientSocket.GetStream();
                }
                ConnectionStatus = "已连接";

                // --- 第二步：发送【配置指令】并校验返回 ---
                byte[] finalConfigCmd = AppendChecksum(_configCmdTemplate); // 加上校验和变成18字节
                WriteDebugLog("发送配置指令: " + BitConverter.ToString(finalConfigCmd));

                await _networkStream.WriteAsync(finalConfigCmd, 0, finalConfigCmd.Length, token);

                byte[] configResp = new byte[9];
                int readCount = await _networkStream.ReadAsync(configResp, 0, configResp.Length, token);

                if (readCount == 9 && configResp.SequenceEqual(_configSuccessResponse))
                {
                    WriteDebugLog("硬件配置确认成功");
                }
                else
                {
                    WriteDebugLog("硬件配置未确认或返回错误");
                    // 这里可以根据硬件要求决定是否继续
                }

                // --- 第三步：发送【开始采样指令】 ---
                WriteDebugLog("发送开始采样指令: " + BitConverter.ToString(_samplingStartCmd));
                await _networkStream.WriteAsync(_samplingStartCmd, 0, _samplingStartCmd.Length, token);

                // --- 第四步：进入数据循环读取 ---
                ConnectionStatus = "数据采集中";
                byte[] readBuf = new byte[4096];
                while (!token.IsCancellationRequested)
                {
                    int bytesRead = await _networkStream.ReadAsync(readBuf, 0, readBuf.Length, token);
                    if (bytesRead == 0) break;

                    lock (_tcpBuffer)
                    {
                        _tcpBuffer.AddRange(readBuf.Take(bytesRead));
                        ParseBuffer(); // 内部进行 55 EE 1032 字节解析
                    }
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                WriteDebugLog("运行异常: " + ex.Message);
            }
            finally
            {
                // --- 第五步：退出时发送【停止采样指令】 ---
                await StopHardwareSampling();
            }
        }

        private async Task StopHardwareSampling()
        {
            try
            {
                if (_networkStream != null && _networkStream.CanWrite)
                {
                    WriteDebugLog("发送停止采样指令: " + BitConverter.ToString(_samplingStopCmd));
                    await _networkStream.WriteAsync(_samplingStopCmd, 0, _samplingStopCmd.Length);
                }
            }
            catch { }
            finally
            {
                _networkStream?.Dispose();
                _clientSocket?.Dispose();
                _tcpListener?.Stop();
                ConnectionStatus = "已停止";
            }
        }

        // 计算历史文件要求的累加校验和 (取低8位)
        private byte[] AppendChecksum(byte[] data)
        {
            int checksum = 0;
            foreach (byte b in data) checksum += b;

            byte[] result = new byte[data.Length + 1];
            Array.Copy(data, result, data.Length);
            result[data.Length] = (byte)(checksum & 0xFF);
            return result;
        }

        #endregion

        #region 持久化逻辑 (消费者)

        private async Task PersistenceConsumerAsync()
        {
            WriteDebugLog("[消费者] 后台持久化任务已启动"); // 【新增】
            var batch = new List<AccelerationData>();

            // 持续监控队列数据
            while (await _dataChannel.Reader.WaitToReadAsync())
            {
                while (_dataChannel.Reader.TryRead(out var data))
                {
                    batch.Add(data);

                    // 满100条或没有即时数据时批量写入
                    if (batch.Count >= 100)
                    {
                        await ExecuteBatchSave(batch);
                        batch.Clear();
                    }
                }

                // 处理剩余不足100条的数据
                if (batch.Count > 0)
                {
                    await ExecuteBatchSave(batch);
                    batch.Clear();
                }
            }
        }

        private async Task ExecuteBatchSave(List<AccelerationData> dataList)
        {
            try
            {
                // 1. 写入 SQLite (使用事务和预编译命令)
                lock (_dbLock)
                {
                    using (var trans = _dbConn.BeginTransaction())
                    {
                        using (var cmd = _dbConn.CreateCommand())
                        {
                            cmd.CommandText = @"INSERT INTO AccelerationData
                                (Timestamp, CaptureIndex, Frequency, Intensity, AccelerationValue)
                                VALUES (@t, @idx, @f, @i, @v)";
                            var pT = cmd.Parameters.Add("@t", SqliteType.Text);
                            var pIdx = cmd.Parameters.Add("@idx", SqliteType.Integer);
                            var pF = cmd.Parameters.Add("@f", SqliteType.Real);
                            var pI = cmd.Parameters.Add("@i", SqliteType.Real);
                            var pV = cmd.Parameters.Add("@v", SqliteType.Real);

                            foreach (var d in dataList)
                            {
                                pT.Value = d.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
                                pIdx.Value = d.CaptureIndex;
                                pF.Value = d.Frequency;
                                pI.Value = d.Intensity;
                                pV.Value = d.AccelerationValue;
                                cmd.ExecuteNonQuery();
                            }
                        }
                        trans.Commit();
                    }
                }

                // 2. 写入 CSV 文件
                if (!string.IsNullOrEmpty(_currentLogFilePath))
                {
                    var lines = dataList.Select(d => $"{d.Timestamp:HH:mm:ss.fff},{d.CaptureIndex},{d.AccelerationValue:F4}");
                    await File.AppendAllLinesAsync(_currentLogFilePath, lines);
                }
                WriteDebugLog($"[批量保存] 成功写入 {dataList.Count} 条记录");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"持久化失败: {ex.Message}");
            }
        }

        #endregion

        #region 初始化与清理

        private void InitDatabase()
        {
            _dbConn = new SqliteConnection($"Data Source={_dbPath}");
            _dbConn.Open();
            using (var cmd = _dbConn.CreateCommand())
            {
                cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS AccelerationData (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Timestamp TEXT,
                    CaptureIndex INTEGER,
                    Frequency REAL,
                    Intensity REAL,
                    AccelerationValue REAL
                );";
                cmd.ExecuteNonQuery();
            }
        }

        private void CleanupConnection()
        {
            _networkStream?.Close();
            _clientSocket?.Close();
            _networkStream = null;
            _clientSocket = null;
        }

        public void Dispose()
        {

            // 【新增】取消事件订阅
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Unsubscribe(OnRecordingStateChanged);

            _cts?.Cancel();
            _dataChannel.Writer.Complete();
            _dbConn?.Close();
            _dbConn?.Dispose();
            _tcpListener?.Stop();
        }

        #endregion

        // 【新增】事件处理方法
        private void OnRecordingStateChanged(bool isRecording)
        {
            WriteDebugLog($"[事件触发] DataRecordingStateEvent = {isRecording}");

            if (isRecording)
            {
                StartRecording();
            }
            else
            {
                StopRecording();
            }
        }
    }
}