using Prism.Events;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RAM100_PRISM_2.Events
{
    /// <summary>
    /// 数据录制状态变更事件
    /// 参数：bool - true表示开始录制，false表示停止录制
    /// </summary>
    public class DataRecordingStateEvent : PubSubEvent<bool> { }
}
