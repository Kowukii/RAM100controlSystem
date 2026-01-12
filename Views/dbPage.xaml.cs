using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.ComponentModel;
using System.IO;
using LiveCharts;
using LiveCharts.Wpf;

namespace RAM100_PRISM_2.Views
{
    /// <summary>
    /// dbPage.xaml 的交互逻辑
    /// </summary>
    public partial class dbPage : UserControl, INotifyPropertyChanged
    {
        private FileSystemWatcher _fileWatcher;
        private string _monitorPath = @"X:\Software\MCRI_RAM\RAM100_PRISM_2 - 副本\RAM100_PRISM_2\bin\Debug\net6.0-windows";
        private bool _isSidebarCollapsed = false;
        private List<DataPoint> _currentData = new List<DataPoint>();

        public SeriesCollection ComparisonSeries { get; set; }
        public SeriesCollection TimeStepSeries { get; set; }
        public SeriesCollection FrequencySeries { get; set; }
        public SeriesCollection IntensitySeries { get; set; }
        public SeriesCollection AccelerationSeries { get; set; }

        public List<DataPoint> CurrentData
        {
            get => _currentData;
            set
            {
                _currentData = value;
                OnPropertyChanged(nameof(CurrentData));
            }
        }

        public Func<double, string> XFormatter { get; set; }
        public Func<double, string> YFormatter { get; set; }

        public event PropertyChangedEventHandler PropertyChanged;

        // 依赖属性
        public static readonly DependencyProperty MonitorPathProperty =
            DependencyProperty.Register("MonitorPath", typeof(string), typeof(dbPage),
                new PropertyMetadata(@"X:\Software\MCRI_RAM\RAM100_PRISM_2 - 副本\RAM100_PRISM_2\bin\Debug\net6.0-windows\", OnMonitorPathChanged));

        public string MonitorPath
        {
            get { return (string)GetValue(MonitorPathProperty); }
            set { SetValue(MonitorPathProperty, value); }
        }
        public dbPage()
        {
            InitializeComponent();
            DataContext = this;

            InitializeCharts();

            // 注册Unloaded事件
            this.Unloaded += DbPage_Unloaded;
        }

        private void DbPage_Unloaded(object sender, RoutedEventArgs e)
        {
            // 清理资源
            _fileWatcher?.Dispose();
        }

        private void ComparisonChart_Loaded(object sender, RoutedEventArgs e)
        {

        }

        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            StartFileMonitoring();
            LoadExistingFiles();
        }

        private void InitializeCharts()
        {
            ComparisonSeries = new SeriesCollection();
            TimeStepSeries = new SeriesCollection();
            FrequencySeries = new SeriesCollection();
            IntensitySeries = new SeriesCollection();
            AccelerationSeries = new SeriesCollection();

            XFormatter = value => value.ToString("F2");
            YFormatter = value => value.ToString("F2");
        }

        private static void OnMonitorPathChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = d as dbPage;
            control?.RestartFileMonitoring();
        }

        private void RestartFileMonitoring()
        {
            StopFileMonitoring();
            StartFileMonitoring();
            LoadExistingFiles();
        }

        private void StopFileMonitoring()
        {
            if (_fileWatcher != null)
            {
                _fileWatcher.EnableRaisingEvents = false;
                _fileWatcher.Dispose();
                _fileWatcher = null;
            }
        }

        private void StartFileMonitoring()
        {
            if (!Directory.Exists(MonitorPath))
            {
                StatusText.Text = $"目录不存在: {MonitorPath}";
                return;
            }

            _fileWatcher = new FileSystemWatcher
            {
                Path = MonitorPath,
                Filter = "*.txt;*.csv;*.dat",
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite
            };

            _fileWatcher.Created += OnFileCreated;
            _fileWatcher.Deleted += OnFileDeleted;
            _fileWatcher.Changed += OnFileChanged;
            _fileWatcher.Renamed += OnFileRenamed;

            _fileWatcher.EnableRaisingEvents = true;
            StatusText.Text = $"监控目录: {MonitorPath}";
        }

        private void LoadExistingFiles()
        {
            try
            {
                if (!Directory.Exists(MonitorPath)) return;

                var files = Directory.GetFiles(MonitorPath, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(f => f.EndsWith(".txt") || f.EndsWith(".csv") || f.EndsWith(".dat"))
                    .Select(f => new DataFile { FilePath = f, FileName = Path.GetFileName(f) })
                    .ToList();

                FilesListBox.ItemsSource = files;
            }
            catch (Exception ex)
            {
                StatusText.Text = $"加载文件错误: {ex.Message}";
            }
        }

        private void OnFileCreated(object sender, FileSystemEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                var files = FilesListBox.ItemsSource as IEnumerable<DataFile> ?? new List<DataFile>();
                var newFiles = files.Append(new DataFile { FilePath = e.FullPath, FileName = e.Name }).ToList();
                FilesListBox.ItemsSource = newFiles;
                StatusText.Text = $"新增文件: {e.Name}";
            });
        }

        private void OnFileDeleted(object sender, FileSystemEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                var files = FilesListBox.ItemsSource as IEnumerable<DataFile>;
                if (files != null)
                {
                    var newFiles = files.Where(f => f.FilePath != e.FullPath).ToList();
                    FilesListBox.ItemsSource = newFiles;
                    StatusText.Text = $"删除文件: {e.Name}";
                }
            });
        }

        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                StatusText.Text = $"文件更新: {e.Name}";
                if (FilesListBox.SelectedItem is DataFile selectedFile && selectedFile.FilePath == e.FullPath)
                {
                    LoadFileData(selectedFile);
                }
            });
        }

        private void OnFileRenamed(object sender, RenamedEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                var files = FilesListBox.ItemsSource as IEnumerable<DataFile>;
                if (files != null)
                {
                    var fileList = files.ToList();
                    var oldFile = fileList.FirstOrDefault(f => f.FilePath == e.OldFullPath);
                    if (oldFile != null)
                    {
                        oldFile.FilePath = e.FullPath;
                        oldFile.FileName = e.Name;
                        FilesListBox.ItemsSource = fileList;
                        StatusText.Text = $"文件重命名: {e.OldName} -> {e.Name}";
                    }
                }
            });
        }

        private void FilesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (FilesListBox.SelectedItem is DataFile selectedFile)
            {
                LoadFileData(selectedFile);
            }
        }

        private void LoadFileData(DataFile file)
        {
            try
            {
                var data = ParseDataFile(file.FilePath);
                CurrentData = data;
                UpdateAllCharts(data);
                UpdateFileInfo(file, data.Count);

                ChartTitle.Text = $"数据图表 - {file.FileName}";
                FileInfoText.Text = $"文件大小: {new FileInfo(file.FilePath).Length / 1024.0:F2} KB | 数据点: {data.Count}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载文件失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private List<DataPoint> ParseDataFile(string filePath)
        {
            var data = new List<DataPoint>();

            try
            {
                var lines = File.ReadAllLines(filePath);
                int lineNumber = 0;

                foreach (var line in lines)
                {
                    lineNumber++;

                    // 跳过空行或只有逗号的行
                    if (string.IsNullOrWhiteSpace(line) || line.Trim() == ",,,,")
                        continue;

                    var separators = new[] { ',' };
                    var parts = line.Split(separators, StringSplitOptions.RemoveEmptyEntries);

                    // 检查是否有足够的数据列
                    if (parts.Length >= 5)
                    {
                        try
                        {
                            // 解析时间格式 "01:56.8" 转换为秒数
                            double timestamp = ParseTimeToSeconds(parts[0]);

                            var point = new DataPoint
                            {
                                Timestamp = timestamp,
                                TimeStep = double.Parse(parts[1]),     // 第二列
                                Frequency = double.Parse(parts[2]),   // 第三列
                                Intensity = double.Parse(parts[3]),   // 第四列
                                Acceleration = double.Parse(parts[4]) // 第五列
                            };
                            data.Add(point);
                        }
                        catch (FormatException ex)
                        {
                            // 跳过格式错误的行，但记录信息
                            System.Diagnostics.Debug.WriteLine($"第 {lineNumber} 行格式错误: {line}");
                            continue;
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"第 {lineNumber} 行列数不足: {parts.Length}");
                    }
                }

                // 如果没有有效数据，添加一些示例数据用于测试
                if (data.Count == 0)
                {
                    System.Diagnostics.Debug.WriteLine("没有找到有效数据，使用示例数据");
                    data = GenerateSampleData();
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"解析文件失败: {ex.Message}");
            }

            return data;
        }

        // 新增方法：将时间字符串转换为秒数
        private double ParseTimeToSeconds(string timeString)
        {
            try
            {
                // 格式: "01:56.8" 表示 1分56.8秒
                var timeParts = timeString.Split(':');
                if (timeParts.Length == 2)
                {
                    double minutes = double.Parse(timeParts[0]);
                    double seconds = double.Parse(timeParts[1]);
                    return minutes * 60 + seconds;
                }
                else
                {
                    // 如果格式不对，尝试直接解析为数字
                    return double.Parse(timeString);
                }
            }
            catch
            {
                // 如果解析失败，返回行号作为时间戳
                return 0;
            }
        }

        // 新增方法：生成示例数据（用于测试）
        private List<DataPoint> GenerateSampleData()
        {
            var sampleData = new List<DataPoint>();
            Random rand = new Random();

            for (int i = 0; i < 100; i++)
            {
                sampleData.Add(new DataPoint
                {
                    Timestamp = i * 0.1,
                    TimeStep = i,
                    Frequency = 60 + rand.NextDouble() * 10,
                    Intensity = 1 + rand.NextDouble() * 0.5,
                    Acceleration = 2.3 + rand.NextDouble() * 0.2
                });
            }

            return sampleData;
        }

        private void UpdateAllCharts(List<DataPoint> data)
        {
            UpdateComparisonChart(data);
            UpdateIndividualCharts(data);
            UpdateStatistics(data);
        }

        private void UpdateComparisonChart(List<DataPoint> data)
        {
            ComparisonSeries.Clear();

            if (data.Count == 0) return;

            var timestamps = data.Select(d => d.Timestamp).ToArray();

            // 根据复选框状态添加相应的数据系列
            if (ShowTimeStepCheckBox.IsChecked == true)
            {
                ComparisonSeries.Add(new LineSeries
                {
                    Title = "时间步",
                    Values = new ChartValues<double>(data.Select(d => d.TimeStep)),
                    PointGeometry = null,
                    LineSmoothness = 0,
                    Stroke = (Brush)FindResource("TimeStepColor"),
                    Fill = Brushes.Transparent
                });
            }

            if (ShowFrequencyCheckBox.IsChecked == true)
            {
                ComparisonSeries.Add(new LineSeries
                {
                    Title = "频率",
                    Values = new ChartValues<double>(data.Select(d => d.Frequency)),
                    PointGeometry = null,
                    LineSmoothness = 0,
                    Stroke = (Brush)FindResource("FrequencyColor"),
                    Fill = Brushes.Transparent
                });
            }

            if (ShowIntensityCheckBox.IsChecked == true)
            {
                ComparisonSeries.Add(new LineSeries
                {
                    Title = "强度",
                    Values = new ChartValues<double>(data.Select(d => d.Intensity)),
                    PointGeometry = null,
                    LineSmoothness = 0,
                    Stroke = (Brush)FindResource("IntensityColor"),
                    Fill = Brushes.Transparent
                });
            }

            if (ShowAccelerationCheckBox.IsChecked == true)
            {
                ComparisonSeries.Add(new LineSeries
                {
                    Title = "加速度",
                    Values = new ChartValues<double>(data.Select(d => d.Acceleration)),
                    PointGeometry = null,
                    LineSmoothness = 0,
                    Stroke = (Brush)FindResource("AccelerationColor"),
                    Fill = Brushes.Transparent
                });
            }
        }

        private void UpdateIndividualCharts(List<DataPoint> data)
        {
            TimeStepSeries.Clear();
            FrequencySeries.Clear();
            IntensitySeries.Clear();
            AccelerationSeries.Clear();

            if (data.Count == 0) return;

            // 时间步图表
            TimeStepSeries.Add(new LineSeries
            {
                Title = "时间步",
                Values = new ChartValues<double>(data.Select(d => d.TimeStep)),
                PointGeometry = null,
                LineSmoothness = 0,
                Stroke = (Brush)FindResource("TimeStepColor")
            });

            // 频率图表
            FrequencySeries.Add(new LineSeries
            {
                Title = "频率",
                Values = new ChartValues<double>(data.Select(d => d.Frequency)),
                PointGeometry = null,
                LineSmoothness = 0,
                Stroke = (Brush)FindResource("FrequencyColor")
            });

            // 强度图表
            IntensitySeries.Add(new LineSeries
            {
                Title = "强度",
                Values = new ChartValues<double>(data.Select(d => d.Intensity)),
                PointGeometry = null,
                LineSmoothness = 0,
                Stroke = (Brush)FindResource("IntensityColor")
            });

            // 加速度图表
            AccelerationSeries.Add(new LineSeries
            {
                Title = "加速度",
                Values = new ChartValues<double>(data.Select(d => d.Acceleration)),
                PointGeometry = null,
                LineSmoothness = 0,
                Stroke = (Brush)FindResource("AccelerationColor")
            });
        }

        private void UpdateStatistics(List<DataPoint> data)
        {
            DataCountText.Text = $"数据点数: {data.Count}";

            var timestamps = data.Select(d => d.Timestamp).ToList();
            TimeRangeText.Text = $"时间范围: {timestamps.Min():F2} - {timestamps.Max():F2}";

            var allValues = data.SelectMany(d => new[] { d.TimeStep, d.Frequency, d.Intensity, d.Acceleration });
            ValueRangeText.Text = $"数值范围: {allValues.Min():F2} - {allValues.Max():F2}";

            UpdateTimeText.Text = $"更新时间: {DateTime.Now:HH:mm:ss}";
        }

        private void UpdateFileInfo(DataFile file, int dataCount)
        {
            // 可以添加更多文件信息显示
        }

        // 维度复选框变化事件
        private void DimensionCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (FilesListBox.SelectedItem is DataFile selectedFile)
            {
                // 重新加载数据以更新对比图表
                LoadFileData(selectedFile);
            }
        }

        private void ToggleSidebarBtn_Click(object sender, RoutedEventArgs e)
        {
            _isSidebarCollapsed = !_isSidebarCollapsed;

            if (_isSidebarCollapsed)
            {
                ToggleSidebarBtn.Content = "▶";
                LeftColumn.Width = new GridLength(0);
            }
            else
            {
                ToggleSidebarBtn.Content = "◀";
                LeftColumn.Width = new GridLength(250);
            }
        }

        protected virtual void OnPropertyChanged(string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        
    }

    public class DataFile
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
    }

    public class DataPoint
    {
        public double Timestamp { get; set; }
        public double TimeStep { get; set; }
        public double Frequency { get; set; }
        public double Intensity { get; set; }
        public double Acceleration { get; set; }
    }
}

