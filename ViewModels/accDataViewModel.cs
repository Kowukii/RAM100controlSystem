using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace RAM100_PRISM_2.ViewModels
{
    public class accDataViewModel : BindableBase, INavigationAware, IRegionMemberLifetime
    {
        private readonly IDataAcquisitionService _dataService;
        public bool KeepAlive => true;

        private readonly InternalSimulator _simulator = new InternalSimulator();

        // 绘图专用缓冲区（滑动窗口）
        private readonly object _bufferLock = new object();
        public List<KeyValuePair<DateTime, double>> ChartBuffer { get; } = new List<KeyValuePair<DateTime, double>>();
        private const int MAX_CHART_POINTS = 1000; // 图表显示最近1000个点

        // --- 绑定属性 ---
        private double _currentValue;
        public double CurrentValue
        {
            get => _currentValue;
            set => SetProperty(ref _currentValue, value);
        }

        private string _connectionStatus;
        public string ConnectionStatus
        {
            get => _connectionStatus;
            set => SetProperty(ref _connectionStatus, value);
        }

        public bool IsRecording => _dataService.IsRecording;

        public double CurrentFrequency
        {
            get => (_dataService as DataAcquisitionService).CurrentFrequency;
            set { (_dataService as DataAcquisitionService).CurrentFrequency = value; RaisePropertyChanged(); }
        }

        // --- 命令 ---
        public DelegateCommand StartRecordCommand { get; }
        public DelegateCommand StopRecordCommand { get; }

        public accDataViewModel(IDataAcquisitionService dataService)
        {
            _dataService = dataService;

            StartRecordCommand = new DelegateCommand(() => _dataService.StartRecording());
            StopRecordCommand = new DelegateCommand(() => _dataService.StopRecording());

            // 绑定开关命令
            ToggleSimulatorCommand = new DelegateCommand<bool?>(OnToggleSimulator);
        }

        private bool _isSimulationMode;
        public bool IsSimulationMode
        {
            get => _isSimulationMode;
            set => SetProperty(ref _isSimulationMode, value);
        }

        public DelegateCommand<bool?> ToggleSimulatorCommand { get; }

        private async void OnToggleSimulator(bool? isChecked)
        {
            if (isChecked == true)
            {
                // 1. 确保主系统已启动并在监听 8234
                _dataService.StartSystem();

                // 2. 延迟一下确保 Listener 已启动，然后启动模拟器
                await Task.Delay(500);
                await _simulator.StartAsync();
            }
            else
            {
                _simulator.Stop();
                // 根据需要决定是否停止主服务
                // _dataService.StopSystem(); 
            }
        }

        // --- 数据回调 ---
        private double _latestValueFromService;

        private void OnDataReceived(object sender, Services.AccelerationData data)
        {
            // 暂存最新值（不立刻触发 PropertyChanged，由 View 的计时器统一触发）
            _latestValueFromService = data.AccelerationValue;

            lock (_bufferLock)
            {
                ChartBuffer.Add(new KeyValuePair<DateTime, double>(data.Timestamp, data.AccelerationValue));
                if (ChartBuffer.Count > MAX_CHART_POINTS)
                {
                    ChartBuffer.RemoveAt(0);
                }
            }
        }

        // --- 供 View 定时调用的刷新方法 ---
        public void RefreshUI()
        {
            // 统一更新属性，触发 UI 变更通知
            CurrentValue = _latestValueFromService;
            ConnectionStatus = _dataService.ConnectionStatus;

            RaisePropertyChanged(nameof(IsRecording));
            StartRecordCommand.RaiseCanExecuteChanged();
            StopRecordCommand.RaiseCanExecuteChanged();
        }

        // --- 导航处理 ---
        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            _dataService.DataReceived += OnDataReceived;
            // 启动系统（如果尚未启动）
            _dataService.StartSystem();
        }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            _dataService.DataReceived -= OnDataReceived; // 必须取消订阅
        }

        //private void OnDataReceived(object sender, Services.AccelerationData e)
        //{
        //    throw new NotImplementedException();
        //}

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;
    }
}