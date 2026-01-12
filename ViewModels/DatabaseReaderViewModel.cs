using LiveCharts;
using LiveCharts.Defaults;
using LiveCharts.Wpf;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace RAM100_PRISM_2.ViewModels
{
    

    public class DatabaseReaderViewModel : INotifyPropertyChanged
    {
        #region 属性

        private string _selectedFolder;
        public string SelectedFolder
        {
            get => _selectedFolder;
            set
            {
                _selectedFolder = value;
                OnPropertyChanged();
                _ = LoadDatabaseFilesAsync();
            }
        }

        private DatabaseFile _selectedDatabaseFile;
        public DatabaseFile SelectedDatabaseFile
        {
            get => _selectedDatabaseFile;
            set
            {
                _selectedDatabaseFile = value;
                OnPropertyChanged();
                _ = LoadDataFromSelectedFileAsync();
            }
        }

        private ObservableCollection<DatabaseFile> _databaseFiles;
        public ObservableCollection<DatabaseFile> DatabaseFiles
        {
            get => _databaseFiles;
            set
            {
                _databaseFiles = value;
                OnPropertyChanged();
            }
        }

        private ObservableCollection<AccelerationData> _accelerationData;
        public ObservableCollection<AccelerationData> AccelerationData
        {
            get => _accelerationData;
            set
            {
                _accelerationData = value;
                OnPropertyChanged();
            }
        }

        private bool _isLoading;
        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                _isLoading = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsNotLoading));
            }
        }

        public bool IsNotLoading => !IsLoading;

        private string _statusMessage;
        public string StatusMessage
        {
            get => _statusMessage;
            set
            {
                _statusMessage = value;
                OnPropertyChanged();
            }
        }

        private int _totalRecords;
        public int TotalRecords
        {
            get => _totalRecords;
            set
            {
                _totalRecords = value;
                OnPropertyChanged();
            }
        }

        private DateTime _startDate = DateTime.Today.AddDays(-7);
        public DateTime StartDate
        {
            get => _startDate;
            set
            {
                _startDate = value;
                OnPropertyChanged();
                _ = ApplyDateFilterAsync();
            }
        }

        private DateTime _endDate = DateTime.Today.AddDays(1);
        public DateTime EndDate
        {
            get => _endDate;
            set
            {
                _endDate = value;
                OnPropertyChanged();
                _ = ApplyDateFilterAsync();
            }
        }

        // 侧边栏状态
        private bool _isSidebarExpanded = true;
        public bool IsSidebarExpanded
        {
            get => _isSidebarExpanded;
            set
            {
                _isSidebarExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SidebarWidth));
            }
        }

        public GridLength SidebarWidth => IsSidebarExpanded ? new GridLength(300) : new GridLength(0);

        // 图表数据
        private SeriesCollection _accelerationSeries;
        public SeriesCollection AccelerationSeries
        {
            get => _accelerationSeries;
            set
            {
                _accelerationSeries = value;
                OnPropertyChanged();
            }
        }

        private Func<double, string> _xFormatter;
        public Func<double, string> XFormatter
        {
            get => _xFormatter;
            set
            {
                _xFormatter = value;
                OnPropertyChanged();
            }
        }

        private Func<double, string> _yFormatter;
        public Func<double, string> YFormatter
        {
            get => _yFormatter;
            set
            {
                _yFormatter = value;
                OnPropertyChanged();
            }
        }

        // 修改默认值为 5
        private int _keepContextPoints = 5;
        public int KeepContextPoints
        {
            get => _keepContextPoints;
            set
            {
                _keepContextPoints = value;
                OnPropertyChanged();
                // 如果属性改变，刷新图表
                if (AccelerationData != null) UpdateChartData(AccelerationData.ToList());
            }
        }
        // 新增：用于存储过滤后的“原始索引”或“时间”，用于X轴显示
        private List<string> _xAxisLabels;

        #endregion

        #region 命令

        public RelayCommand SelectFolderCommand { get; }
        public RelayCommand RefreshCommand { get; }
        public RelayCommand ExportToCsvCommand { get; }
        public RelayCommand ToggleSidebarCommand { get; }

        #endregion

        #region 增改属性

        // 1. 静止阈值：低于此值且持续一段时间的数据将被略过
        private double _silenceThreshold = 0.14;
        public double SilenceThreshold
        {
            get => _silenceThreshold;
            set { _silenceThreshold = value; OnPropertyChanged(); }
        }
        // 2. 断点标记序列：红色竖线
        private SeriesCollection _gapSeries;
        public SeriesCollection GapSeries
        {
            get => _gapSeries;
            set { _gapSeries = value; OnPropertyChanged(); }
        }
        // 3. 时间映射表：索引 -> 真实时间
        private List<DateTime> _timeMap;

        #endregion

        public DatabaseReaderViewModel()
        {
            DatabaseFiles = new ObservableCollection<DatabaseFile>();
            AccelerationData = new ObservableCollection<AccelerationData>();
            AccelerationSeries = new SeriesCollection();

            GapSeries = new SeriesCollection(); // 初始化断点序列

            // 初始化XY轴格式化器
            XFormatter = value => new DateTime((long)value).ToString("HH:mm:ss.fff");
            YFormatter = value => value.ToString("F0");

            SelectFolderCommand = new RelayCommand(SelectFolder);
            RefreshCommand = new RelayCommand(async () => await RefreshDataAsync());
            ExportToCsvCommand = new RelayCommand(ExportToCsv);
            ToggleSidebarCommand = new RelayCommand(ToggleSidebar);

            // 默认选择应用程序的Data文件夹
            SelectedFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
        }

        #region 公共方法

        public async Task LoadDatabaseFilesAsync()
        {
            if (string.IsNullOrEmpty(SelectedFolder) || !Directory.Exists(SelectedFolder))
                return;

            IsLoading = true;
            StatusMessage = "正在扫描数据库文件...";

            try
            {
                await Task.Run(() =>
                {
                    var files = Directory.GetFiles(SelectedFolder, "AccelerationData_*.db", SearchOption.AllDirectories)
                        .Select(file => new DatabaseFile
                        {
                            FilePath = file,
                            FileName = Path.GetFileName(file),
                            Folder = Path.GetDirectoryName(file),
                            FileSize = new FileInfo(file).Length,
                            CreationTime = File.GetCreationTime(file),
                            LastModified = File.GetLastWriteTime(file)
                        })
                        .OrderByDescending(f => f.LastModified)
                        .ToList();

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        DatabaseFiles.Clear();
                        foreach (var file in files)
                        {
                            DatabaseFiles.Add(file);
                        }
                        StatusMessage = $"找到 {files.Count} 个数据库文件";
                    });
                });
            }
            catch (Exception ex)
            {
                StatusMessage = $"扫描文件时出错: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        public async Task LoadDataFromSelectedFileAsync()
        {
            if (SelectedDatabaseFile == null)
                return;

            IsLoading = true;
            StatusMessage = "正在加载数据...";

            try
            {
                await Task.Run(() =>
                {
                    var data = ReadAccelerationData(SelectedDatabaseFile.FilePath, StartDate, EndDate);

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        AccelerationData.Clear();
                        foreach (var item in data)
                        {
                            AccelerationData.Add(item);
                        }
                        TotalRecords = data.Count;
                        StatusMessage = $"已加载 {data.Count} 条记录";

                        // 更新图表
                        UpdateChartData(data);
                    });
                });
            }
            catch (Exception ex)
            {
                StatusMessage = $"加载数据时出错: {ex.Message}";
                AccelerationData.Clear();
                TotalRecords = 0;
                AccelerationSeries.Clear();
            }
            finally
            {
                IsLoading = false;
            }
        }

        public async Task ApplyDateFilterAsync()
        {
            if (SelectedDatabaseFile != null)
            {
                await LoadDataFromSelectedFileAsync();
            }
        }

        // 替换 SelectFolder 方法，使用 WPF 的 FolderBrowserDialog
        private void SelectFolder()
        {
            var dialog = new OpenFileDialog
            {
                CheckFileExists = false,
                CheckPathExists = true,
                FileName = "选择文件夹",
                Filter = "文件夹|.",
                Title = "选择包含数据库文件的文件夹"
            };

            if (dialog.ShowDialog() == true)
            {
                var selectedPath = Path.GetDirectoryName(dialog.FileName);
                if (!string.IsNullOrEmpty(selectedPath))
                {
                    SelectedFolder = selectedPath;
                }
            }
        }

        private async Task RefreshDataAsync()
        {
            await LoadDatabaseFilesAsync();
        }

        private void ExportToCsv()
        {
            if (AccelerationData.Count == 0)
            {
                StatusMessage = "没有数据可导出";
                return;
            }

            try
            {
                var saveFileDialog = new SaveFileDialog
                {
                    Filter = "CSV文件 (*.csv)|*.csv",
                    FileName = $"AccelerationData_Export_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
                };

                if (saveFileDialog.ShowDialog() == true)
                {
                    using (var writer = new StreamWriter(saveFileDialog.FileName, false, System.Text.Encoding.UTF8))
                    {
                        // 写入标题行
                        writer.WriteLine("时间戳,采集索引,频率,强度,加速度值");

                        // 写入数据
                        foreach (var data in AccelerationData)
                        {
                            writer.WriteLine($"{data.Timestamp:yyyy-MM-dd HH:mm:ss.fff},{data.CaptureIndex},{data.Frequency},{data.Intensity},{data.AccelerationValue:F10}");
                        }
                    }

                    StatusMessage = $"数据已导出到: {saveFileDialog.FileName}";
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"导出失败: {ex.Message}";
            }
        }

        private void ToggleSidebar()
        {
            IsSidebarExpanded = !IsSidebarExpanded;
        }

        private (ChartValues<ObservablePoint> Points, ChartValues<ObservablePoint> GapLines, List<string> Labels)
    ProcessSmartData(List<AccelerationData> sourceData)
        {
            var resultPoints = new ChartValues<ObservablePoint>();
            var resultGapLines = new ChartValues<ObservablePoint>();
            var labels = new List<string>();

            int n = sourceData.Count;
            if (n == 0) return (resultPoints, resultGapLines, labels);

            // ==========================================
            // 第一步：标记需要保留的数据点 (Flagging)
            // ==========================================
            bool[] keepMask = new bool[n];
            double threshold = Math.Abs(SilenceThreshold);
            int context = KeepContextPoints; // 这里就是你要求的 5

            // 为了性能，先找出所有峰值
            for (int i = 0; i < n; i++)
            {
                // 判定条件：绝对值大于阈值
                if (Math.Abs(sourceData[i].AccelerationValue) > threshold)
                {
                    // 这里的逻辑是：只要有一个点超标，它前后 range 范围内的点都标记为 true
                    int start = Math.Max(0, i - context);
                    int end = Math.Min(n - 1, i + context);

                    // 标记这个区间保留
                    // 优化：如果 start 已经被标记过，可以跳过重复标记，但这在 bool[] 赋值中开销很小
                    for (int k = start; k <= end; k++)
                    {
                        keepMask[k] = true;
                    }

                    // 这是一个小的循环优化：
                    // 如果我们已经标记到了 end，外层循环没必要再检查 i 到 end 之间的点了，
                    // 除非这些点的值比当前点大能扩展更远。
                    // 简单起见，这里不跳步，保证逻辑最准确。
                }
            }

            // ==========================================
            // 第二步：构建紧凑的图表数据 (Remapping)
            // ==========================================

            // 获取Y轴范围用于画竖线
            double yMin = sourceData.Min(d => d.AccelerationValue) * 1.1;
            double yMax = sourceData.Max(d => d.AccelerationValue) * 1.1;
            if (yMin == yMax) { yMin -= 1; yMax += 1; } // 防止由0造成的死线

            int currentVisualIndex = 0; // 这是图表上的 X 坐标：0, 1, 2, 3...
            bool lastWasKept = false;   // 用于检测断层

            for (int i = 0; i < n; i++)
            {
                if (keepMask[i])
                {
                    // --- 检测断层 ---
                    // 如果当前点保留，但上一个点没保留（且不是第一个点），说明中间被切掉了
                    // 我们需要在这里画一条红线
                    if (currentVisualIndex > 0 && !lastWasKept)
                    {
                        // 在 currentVisualIndex - 0.5 的位置画竖线
                        double gapX = currentVisualIndex - 0.5;
                        resultGapLines.Add(new ObservablePoint(gapX, double.NaN)); // 抬笔
                        resultGapLines.Add(new ObservablePoint(gapX, yMin));       // 落笔
                        resultGapLines.Add(new ObservablePoint(gapX, yMax));       // 画线
                        resultGapLines.Add(new ObservablePoint(gapX, double.NaN)); // 抬笔
                    }

                    // --- 添加数据点 ---
                    // 注意：X 值使用 currentVisualIndex，而不是 sourceData[i].CaptureIndex
                    // 这样能保证图表上点是紧挨着的，没有空白
                    resultPoints.Add(new ObservablePoint(currentVisualIndex, sourceData[i].AccelerationValue));

                    // --- 记录标签 ---
                    // 你可以选择显示 时间 或 原始Index
                    // 方案A: 显示时间
                    labels.Add(sourceData[i].Timestamp.ToString("HH:mm:ss.fff"));
                    // 方案B: 显示原始Index (如果你更关心 Index)
                    // labels.Add(sourceData[i].CaptureIndex.ToString());

                    currentVisualIndex++;
                    lastWasKept = true;
                }
                else
                {
                    lastWasKept = false;
                }
            }

            return (resultPoints, resultGapLines, labels);
        }

        private void UpdateChartData(List<AccelerationData> rawData)
        {
            if (rawData == null || rawData.Count == 0)
            {
                AccelerationSeries.Clear();
                return;
            }

            try
            {
                // 1. 运行智能过滤
                var processResult = ProcessSmartData(rawData);
                var visualPoints = processResult.Points;
                var gapLines = processResult.GapLines;

                // 2. 更新 X 轴标签映射
                // _xAxisLabels 存储的是：图表上 X=0 对应的时间, X=1 对应的时间...
                _xAxisLabels = processResult.Labels;

                // 3. 配置 X 轴格式化器 (关键步骤！)
                // 图表传入的是 double 类型的 0, 1, 2...
                // 我们通过这个 index 去 _xAxisLabels 列表里找对应的字符串显示
                XFormatter = value =>
                {
                    int index = (int)value;
                    if (_xAxisLabels != null && index >= 0 && index < _xAxisLabels.Count)
                    {
                        return _xAxisLabels[index];
                    }
                    return "";
                };

                Application.Current.Dispatcher.Invoke(() =>
                {
                    AccelerationSeries.Clear();

                    // 添加主波形数据
                    AccelerationSeries.Add(new LineSeries
                    {
                        Title = "采集数据",
                        Values = visualPoints, // X是连续整数，Y是实际值
                        PointGeometry = null,  // 不显示数据点圆圈，提升性能
                        LineSmoothness = 0,    // 不用曲线平滑，还原真实波动
                        StrokeThickness = 1.5,
                        Fill = Brushes.Transparent,
                        Stroke = Brushes.DodgerBlue
                    });

                    // 添加断点分割线 (红色虚线)
                    if (gapLines.Count > 0)
                    {
                        AccelerationSeries.Add(new LineSeries
                        {
                            Title = "时间断点",
                            Values = gapLines,
                            PointGeometry = null,
                            StrokeThickness = 1,
                            StrokeDashArray = new DoubleCollection { 4, 2 }, // 虚线
                            Stroke = Brushes.Red,
                            Fill = Brushes.Transparent
                        });
                    }
                });

                // 更新状态栏
                double compressionRatio = 100.0 * (1.0 - (double)visualPoints.Count / rawData.Count);
                StatusMessage = $"原始: {rawData.Count} | 显示: {visualPoints.Count} | 压缩率: {compressionRatio:F1}% (前后保留{KeepContextPoints}点)";
            }
            catch (Exception ex)
            {
                StatusMessage = $"图表处理错误: {ex.Message}";
            }
        }

        

        private List<AccelerationData> SampleData(List<AccelerationData> data, int maxPoints)
        {
            if (data.Count <= maxPoints)
                return data;

            var sampledData = new List<AccelerationData>();
            int step = data.Count / maxPoints;

            for (int i = 0; i < data.Count; i += step)
            {
                if (sampledData.Count < maxPoints)
                {
                    sampledData.Add(data[i]);
                }
                else
                {
                    break;
                }
            }

            return sampledData;
        }

        private List<AccelerationData> ReadAccelerationData(string databasePath, DateTime startDate, DateTime endDate)
        {
            var data = new List<AccelerationData>();

            try
            {
                using (var connection = new SqliteConnection($"Data Source={databasePath}"))
                {
                    connection.Open();

                    string query = @"
                        SELECT Timestamp, CaptureIndex, Frequency, Intensity, AccelerationValue
                        FROM AccelerationData
                        
                        ORDER BY Timestamp";
                    //WHERE Timestamp BETWEEN @StartTime AND @EndTime

                    using (var command = new SqliteCommand(query, connection))
                    {
                        //command.Parameters.AddWithValue("@StartTime", startDate.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                        //command.Parameters.AddWithValue("@EndTime", endDate.ToString("yyyy-MM-dd HH:mm:ss.fff"));

                        using (var reader = command.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                data.Add(new AccelerationData
                                {
                                    Timestamp = DateTime.Parse(reader["Timestamp"].ToString()),
                                    CaptureIndex = Convert.ToInt64(reader["CaptureIndex"]),
                                    Frequency = Convert.ToDouble(reader["Frequency"]),
                                    Intensity = Convert.ToDouble(reader["Intensity"]),
                                    AccelerationValue = Convert.ToDouble(reader["AccelerationValue"])
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"读取数据库失败: {ex.Message}", ex);
            }

            return data;
        }

        #endregion

        #region INotifyPropertyChanged 实现

        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #endregion
    }

    #region 数据模型

    public class DatabaseFile
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
        public string Folder { get; set; }
        public long FileSize { get; set; }
        public DateTime CreationTime { get; set; }
        public DateTime LastModified { get; set; }

        public string FileSizeFormatted
        {
            get
            {
                if (FileSize >= 1024 * 1024)
                    return $"{(FileSize / (1024.0 * 1024.0)):F2} MB";
                else if (FileSize >= 1024)
                    return $"{(FileSize / 1024.0):F2} KB";
                else
                    return $"{FileSize} B";
            }
        }

        public string DisplayName => $"{FileName} ({FileSizeFormatted})";
    }

    public class AccelerationData
    {
        public DateTime Timestamp { get; set; }
        public long CaptureIndex { get; set; }
        public double Frequency { get; set; }
        public double Intensity { get; set; }
        public double AccelerationValue { get; set; }
    }

    #endregion

    #region RelayCommand 实现

    public class RelayCommand : System.Windows.Input.ICommand
    {
        private readonly Action _execute;
        private readonly Func<bool> _canExecute;

        public RelayCommand(Action execute, Func<bool> canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        public event EventHandler CanExecuteChanged
        {
            add { System.Windows.Input.CommandManager.RequerySuggested += value; }
            remove { System.Windows.Input.CommandManager.RequerySuggested -= value; }
        }

        public bool CanExecute(object parameter) => _canExecute?.Invoke() ?? true;

        public void Execute(object parameter) => _execute();
    }

    #endregion
}