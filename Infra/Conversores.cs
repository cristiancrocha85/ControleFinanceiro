using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ControleFinanceiro.Infra
{
    /// <summary>true → Visible; false → Collapsed. Com ConverterParameter="inverter" faz o contrário.</summary>
    public sealed class BoolVisibilidade : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool v = value is bool b && b;
            if (string.Equals(parameter as string, "inverter", StringComparison.OrdinalIgnoreCase)) v = !v;
            return v ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is Visibility vis && vis == Visibility.Visible;
    }

    /// <summary>Para RadioButtons do menu: marcado quando o valor é igual ao parâmetro.</summary>
    public sealed class IgualParametro : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            string.Equals(value as string, parameter as string, StringComparison.Ordinal);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is bool b && b ? parameter : Binding.DoNothing;
    }

    /// <summary>Objeto nulo ou texto vazio → Collapsed.</summary>
    public sealed class NuloVisibilidade : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool vazio = value == null || (value is string s && s.Length == 0);
            if (string.Equals(parameter as string, "inverter", StringComparison.OrdinalIgnoreCase)) vazio = !vazio;
            return vazio ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    /// <summary>Vários bool: Visible só quando todos são true.</summary>
    public sealed class TodosVerdadeiros : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values != null && values.All(v => v is bool b && b) ? Visibility.Visible : Visibility.Collapsed;

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    /// <summary>Texto "#RRGGBB" → pincel (cores fixas das categorias).</summary>
    public sealed class CorPincel : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                return new System.Windows.Media.BrushConverter().ConvertFromString(value as string ?? "#8A93A3");
            }
            catch
            {
                return System.Windows.Media.Brushes.Gray;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
