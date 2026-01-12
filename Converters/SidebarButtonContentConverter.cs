using System;
using System.Globalization;
using System.Windows.Data;

namespace RAM100_PRISM_2.Views
{
    public class SidebarButtonContentConverter : IValueConverter
    {
        public static SidebarButtonContentConverter Instance { get; } = new SidebarButtonContentConverter();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isExpanded)
            {
                return isExpanded ? "◀" : "▶";
            }
            return "▶";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}