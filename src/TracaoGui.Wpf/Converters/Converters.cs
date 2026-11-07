using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using TracaoGui.Wpf.ViewModels;

namespace TracaoGui.Wpf.Converters;

/// <summary>Tone → pincel do tema. Parâmetro "soft" devolve o fundo claro do mesmo tom (chips).</summary>
public sealed class ToneBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var soft = parameter as string == "soft";
        var tone = value is Tone t ? t : Tone.Neutral;
        var key = tone switch
        {
            Tone.Accent => soft ? "AccentSoftBrush" : "AccentBrush",
            Tone.Ok => soft ? "OkSoftBrush" : "OkBrush",
            Tone.Warn => soft ? "WarnSoftBrush" : "WarnBrush",
            Tone.Critical => soft ? "CriticalSoftBrush" : "CriticalBrush",
            _ => soft ? "SurfaceAltBrush" : "InkSubtleBrush",
        };
        return Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>bool → Visibility. Parâmetro "invert" inverte.</summary>
public sealed class BoolVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var b = value is true;
        if (parameter as string == "invert")
        {
            b = !b;
        }

        return b ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Destaca o próximo passo da sequência: devolve "next" quando o valor (passo sugerido) é igual ao parâmetro.
/// O estilo StepButton troca para o azul de destaque com Tag = "next".
/// </summary>
public sealed class StepTagConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string s && s == parameter as string ? "next" : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
