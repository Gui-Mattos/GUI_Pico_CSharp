using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TracaoGui.Wpf.ViewModels;

namespace TracaoGui.Wpf.Views;

/// <summary>
/// Guia Ensaio. O código aqui é só o jog de segurar: pressionar inicia, e qualquer forma de "soltar" (botão solto,
/// ponteiro saiu, captura perdida, botão desabilitado, toque levantado) para. A Pico ainda para sozinha se o
/// reenvio de 200 ms parar por 500 ms (homem-morto no firmware).
/// </summary>
public partial class EnsaioView : UserControl
{
    public EnsaioView()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private static int Dir(object sender) =>
        sender is FrameworkElement { Tag: string t } && int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d < 0
            ? -1
            : 1;

    // mouse: o próprio Button captura o ponteiro e acende IsPressed; aqui só liga e desliga o jog
    private void Jog_Down(object sender, MouseButtonEventArgs e)
    {
        if (sender is Button { IsEnabled: true })
        {
            Vm?.JogStart(Dir(sender));
        }
    }

    private void Jog_Up(object sender, MouseButtonEventArgs e) => Vm?.JogStop();

    private void Jog_Lost(object sender, MouseEventArgs e) => Vm?.JogStop();

    private void Jog_EnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
        {
            Vm?.JogStop();
        }
    }

    private void Jog_TouchDown(object sender, TouchEventArgs e)
    {
        if (sender is Button { IsEnabled: true } b)
        {
            b.CaptureTouch(e.TouchDevice);
            Vm?.JogStart(Dir(sender));
            e.Handled = true;
        }
    }

    private void Jog_TouchUp(object sender, TouchEventArgs e)
    {
        Vm?.JogStop();
        if (sender is Button b)
        {
            b.ReleaseTouchCapture(e.TouchDevice);
        }

        e.Handled = true;
    }

    private void Jog_LostTouch(object sender, TouchEventArgs e) => Vm?.JogStop();
}
