using RAM100_PRISM_2.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Threading;

namespace RAM100_PRISM_2.Views
{
    public partial class acceDataView : UserControl, IDisposable
    {
        private accDataViewModel _viewModel;
        private DispatcherTimer _uiTimer;
        private ScottPlot.Plottable.ScatterPlot _scatter;

        // 预分配数组，避免 30FPS 的循环中不断 new 数组
        private double[] _renderXs = new double[1000];
        private double[] _renderYs = new double[1000];
        private bool _isDisposed = false;

        public acceDataView()
        {
            InitializeComponent();
            InitChart();

            // 初始化定时器：33ms (约30帧)
            _uiTimer = new DispatcherTimer(DispatcherPriority.Render);
            _uiTimer.Interval = TimeSpan.FromMilliseconds(33);
            _uiTimer.Tick += OnUiTimerTick;

            this.Loaded += (s, e) =>
            {
                _viewModel = this.DataContext as accDataViewModel;
                _uiTimer.Start();
            };

            this.Unloaded += (s, e) =>
            {
                _uiTimer.Stop();
            };
        }

        private void InitChart()
        {
            // 初始化 ScottPlot 样式
            wpfPlot.Plot.Style(ScottPlot.Style.Default);
            wpfPlot.Plot.Title("实时加速度数据");
            wpfPlot.Plot.XAxis.DateTimeFormat(true);
            wpfPlot.Plot.XAxis.TickLabelFormat("HH:mm:ss", dateTimeFormat: true);
            wpfPlot.Plot.YLabel("加速度 (g)");

            // 修改 X 轴刻度数字大小
            wpfPlot.Plot.XAxis.TickLabelStyle(fontSize: 18);

            // 修改 Y 轴刻度数字大小
            wpfPlot.Plot.YAxis.TickLabelStyle(fontSize: 18);

            // 先添加一个空的 ScatterPlot
            _scatter = wpfPlot.Plot.AddScatter(_renderXs, _renderYs);
            _scatter.MarkerSize = 0; // 只画线，不画点，提高性能

            wpfPlot.Refresh();
        }

        private void OnUiTimerTick(object sender, EventArgs e)
        {
            if (_viewModel == null || _isDisposed) return;

            // 1. 同步 ViewModel 中的文字属性
            _viewModel.RefreshUI();

            // 2. 更新图表数据
            int count = 0;
            lock (_viewModel.ChartBuffer)
            {
                count = _viewModel.ChartBuffer.Count;
                if (count == 0) return;

                // 快速拷贝到预分配数组
                for (int i = 0; i < count; i++)
                {
                    _renderXs[i] = _viewModel.ChartBuffer[i].Key.ToOADate();
                    _renderYs[i] = _viewModel.ChartBuffer[i].Value;
                }
            }

            // 3. 提交更新给 ScottPlot
            // 注意：ScottPlot 4.x ScatterPlot 使用数组引用，需要重新赋值或调用 Update
            _scatter.Update(_renderXs.Take(count).ToArray(), _renderYs.Take(count).ToArray());

            // 4. 自动调整坐标轴（保持 15 秒滑动窗口）
            double lastTime = _renderXs[count - 1];
            double windowSize = TimeSpan.FromSeconds(15).TotalDays;
            wpfPlot.Plot.SetAxisLimitsX(lastTime - windowSize, lastTime + TimeSpan.FromSeconds(5).TotalDays);
            wpfPlot.Plot.SetAxisLimitsY(-1, 100);

            // 5. 渲染绘图
            wpfPlot.Render();
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                _uiTimer?.Stop();
                _isDisposed = true;
            }
        }
    }
}