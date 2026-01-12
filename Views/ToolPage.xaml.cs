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
using System.Windows.Shapes;

namespace RAM100_PRISM_2.Views
{
    /// <summary>
    /// ToolPage.xaml 的交互逻辑
    /// </summary>
    public partial class ToolPage : UserControl
    {
        public ToolPage()
        {
            InitializeComponent();
        }

        // 1. 获得键盘焦点时全选
        private void TextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                textBox.SelectAll();
            }
        }

        // 2. 鼠标左键按下时的预处理
        private void TextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 只有当TextBox当前没有焦点时才处理
            if (sender is TextBox textBox && !textBox.IsKeyboardFocusWithin)
            {
                e.Handled = true; // 阻止默认的"点击放置光标"行为
                textBox.Focus();  // 手动触发聚焦，这将进而触发上面的 GotKeyboardFocus
            }
        }
    }
}
