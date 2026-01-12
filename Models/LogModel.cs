using System;
using Prism.Mvvm;


namespace RAM100_PRISM_2.Models
{
    // 用于定义单条日志的数据结构
    public class LogModel : BindableBase
    {
        private DateTime _timestamp;
        private string _message;
        private string _stackTrace;
        private bool _isError;

        public DateTime Timestamp
        {
            get => _timestamp;
            set => SetProperty(ref _timestamp, value);
        }

        // 日志的主要标题信息
        public string Message
        {
            get => _message;
            set => SetProperty(ref _message, value);
        }

        // 详细信息（如堆栈追踪）
        public string StackTrace
        {
            get => _stackTrace;
            set => SetProperty(ref _stackTrace, value);
        }

        // 标记是否为错误日志
        public bool IsError
        {
            get => _isError;
            set => SetProperty(ref _isError, value);
        }

        // 用于UI显示的完整文本
        public string FullText => $"{Message}\n{StackTrace}".Trim();
    }
}
