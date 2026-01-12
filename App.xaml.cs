using Prism.DryIoc;
using Prism.Events;
using Prism.Ioc;
using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Services;
using RAM100_PRISM_2.ViewModels;
using RAM100_PRISM_2.Views;
using System.Windows;
using System.Windows.Controls;

namespace RAM100_PRISM_2
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : PrismApplication
    {
        protected override Window CreateShell()
        {
            return Container.Resolve<MainWindow>();
        }

        protected override void RegisterTypes(IContainerRegistry containerRegistry)
        {

            containerRegistry.RegisterForNavigation<ViewA>("PageManulRun");
            containerRegistry.RegisterForNavigation<ViewB>("PageAutoRun");
            containerRegistry.RegisterForNavigation<Index>("PageIndex");
            containerRegistry.RegisterForNavigation<LvcView>("PageLvc");
            containerRegistry.RegisterForNavigation<SpView>("PageSp");
            containerRegistry.RegisterForNavigation<ManulControl>("PageMC");
            containerRegistry.RegisterForNavigation<PresetManager>("PagePM");
            containerRegistry.RegisterForNavigation<AutoControl>("PageAC");



            containerRegistry.RegisterForNavigation<SplitMiddleView>("PageSM");
            containerRegistry.RegisterForNavigation<ManulRightWidget>("PageMRW");
            containerRegistry.RegisterForNavigation<AutoRightWidget>("PageARW");
            containerRegistry.RegisterForNavigation<acceDataView>("PageAcc");
            containerRegistry.RegisterDialog<MsgView, MsgViewModel>("Question");

            containerRegistry.RegisterForNavigation<DirectionPDF>("PageDirection");
            containerRegistry.RegisterForNavigation<ToolPage>("PageTool");
            containerRegistry.RegisterForNavigation<DatabaseReaderView>("Pagedb");

            containerRegistry.RegisterSingleton<IDataAcquisitionService, DataAcquisitionService>();
            containerRegistry.RegisterSingleton<IEventAggregator, EventAggregator>();

            containerRegistry.RegisterForNavigation<LogAnalyzerView, LogAnalyzerViewModel>("PageLA");
        }

        protected override void OnInitialized()
        {
            base.OnInitialized();

            // 获取 PRISM 区域管理器，用于导航
            var regionManager = Container.Resolve<IRegionManager>();
            // 启动时导航到 Index 页面，填充 ContentRegion
            regionManager.RequestNavigate("ContentRegion", "PageIndex");
        }

        protected override void ConfigureViewModelLocator()
        {
            base.ConfigureViewModelLocator();

            // 手动关联：当显示 acceDataView 时，自动创建并绑定 accDataViewModel
            ViewModelLocationProvider.Register<acceDataView, accDataViewModel>();

            // 如果你有多个不符合规则的，依次写在这里
            // ViewModelLocationProvider.Register<ViewA, ViewModelB>();
        }

    }


}

