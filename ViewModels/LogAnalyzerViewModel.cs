using Prism.Commands;
using Prism.Mvvm;
using RAM100_PRISM_2.Models;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace RAM100_PRISM_2.ViewModels
{
    // 定义一个简单的文件模型，方便UI绑定
    public class LogFileItem
    {
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public DateTime LastWriteTime { get; set; }
    }

    public class LogAnalyzerViewModel : BindableBase
    {
        private ObservableCollection<LogFileItem> _logFiles;
        private LogFileItem _selectedFile;
        private ObservableCollection<LogModel> _logs;
        private LogModel _selectedLog;
        private string _logDirectory;
        private int _errorCount;
        private string _fileContent;
        public string FileContent
        {
            get => _fileContent;
            set => SetProperty(ref _fileContent, value);
        }

        public LogAnalyzerViewModel()
        {
            LogFiles = new ObservableCollection<LogFileItem>();
            Logs = new ObservableCollection<LogModel>();
            RefreshCommand = new DelegateCommand(RefreshFileList);

            // 默认日志路径：当前运行目录下的 DebugLogs2 文件夹
            // 根据你的日志: ...\bin\Debug\net6.0-windows\DebugLogs2
            _logDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DebugLogs2");

            // 初始化时加载文件列表
            RefreshFileList();
        }

        // --- 属性 ---

        public ObservableCollection<LogFileItem> LogFiles
        {
            get => _logFiles;
            set => SetProperty(ref _logFiles, value);
        }

        public LogFileItem SelectedFile
        {
            get => _selectedFile;
            set
            {
                if (SetProperty(ref _selectedFile, value))
                {
                    // 当选中的文件改变时，立即加载并解析
                    if (value != null)
                    {
                        LoadAndParseLogs(value.FullPath);
                    }
                }
            }
        }

        

        public ObservableCollection<LogModel> Logs
        {
            get => _logs;
            set => SetProperty(ref _logs, value);
        }

        public LogModel SelectedLog
        {
            get => _selectedLog;
            set => SetProperty(ref _selectedLog, value);
        }

        public int ErrorCount
        {
            get => _errorCount;
            set => SetProperty(ref _errorCount, value);
        }

        public DelegateCommand RefreshCommand { get; }

        // --- 方法 ---

        private void RefreshFileList()
        {
            LogFiles.Clear();
            Logs.Clear();
            SelectedLog = null;
            ErrorCount = 0;

            if (!Directory.Exists(_logDirectory))
            {
                // 如果文件夹不存在，尝试创建或者仅仅是提示（此处静默处理，以免弹窗打扰）
                return;
            }

            // 获取所有 txt 文件，按最后修改时间倒序排列（最新的在最上面）
            var dirInfo = new DirectoryInfo(_logDirectory);
            var files = dirInfo.GetFiles("*.txt")
                               .OrderByDescending(f => f.LastWriteTime)
                               .Select(f => new LogFileItem
                               {
                                   FileName = f.Name,
                                   FullPath = f.FullName,
                                   LastWriteTime = f.LastWriteTime
                               });

            LogFiles.AddRange(files);

            // 默认选中第一个文件（最新的）
            if (LogFiles.Any())
            {
                SelectedFile = LogFiles.First();
            }
        }

        private void LoadAndParseLogs(string path)
        {
            FileContent = string.Empty; // 清空旧内容

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;

            try
            {
                // 使用 FileShare.ReadWrite 允许在文件被其他程序占用（写入）时读取
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    //string content = reader.ReadToEnd();
                    //// 这里为了复用之前的逻辑，按行分割
                    //string[] lines = content.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    //ParseLines(lines);

                    FileContent = reader.ReadToEnd();
                }
            }
            catch (Exception ex)
            {
                // 这里可以添加一个伪造的LogModel显示错误，或者弹窗
                Logs.Add(new LogModel
                {
                    Timestamp = DateTime.Now,
                    Message = $"读取文件出错: {ex.Message}",
                    IsError = true
                });
            }
        }

        private void ParseLines(string[] lines)
        {
            LogModel currentLog = null;
            // 正则匹配: [2025-12-03 17:05:38.068]
            var regex = new Regex(@"^\[(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3})\] (.*)");

            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                var match = regex.Match(line);
                if (match.Success)
                {
                    currentLog = new LogModel
                    {
                        Timestamp = DateTime.Parse(match.Groups[1].Value),
                        Message = match.Groups[2].Value,
                        StackTrace = ""
                    };

                    if (currentLog.Message.Contains("失败") ||
                        currentLog.Message.Contains("Exception") ||
                        currentLog.Message.Contains("Error"))
                    {
                        currentLog.IsError = true;
                    }

                    Logs.Add(currentLog);
                }
                else
                {
                    if (currentLog != null)
                    {
                        currentLog.StackTrace += line + Environment.NewLine;
                        if (line.Contains("Exception") || line.Contains("Error"))
                        {
                            currentLog.IsError = true;
                        }
                    }
                }
            }

            ErrorCount = Logs.Count(x => x.IsError);
        }
    }
}