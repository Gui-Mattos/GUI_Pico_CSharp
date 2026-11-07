using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TracaoGui.Wpf.ViewModels;

namespace TracaoGui.Wpf.Views;

/// <summary>
/// Guia Calibração. A lógica está em CalibrationViewModel; aqui só a senha (PasswordBox), a rolagem do log e o jog de
/// segurar (mesma regra da guia Ensaio: qualquer forma de "soltar" para; a Pico para sozinha sem o reenvio). O jog usa
/// a velocidade lenta e o limite de força escolhidos nesta guia.
/// </summary>
public partial class CalibracaoView : UserControl
{
    public CalibracaoView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is CalibrationViewModel old)
            {
                old.Log.CollectionChanged -= Log_CollectionChanged;
            }

            if (e.NewValue is CalibrationViewModel vm)
            {
                vm.Log.CollectionChanged += Log_CollectionChanged;
            }
        };
    }

    private void Unlock_Click(object sender, RoutedEventArgs e) => TryUnlock();

    private void PasswordInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            TryUnlock();
            e.Handled = true;
        }
    }

    private void TryUnlock()
    {
        if (DataContext is CalibrationViewModel vm)
        {
            vm.Unlock(PasswordInput.Password);
        }

        PasswordInput.Clear();
    }

    private void Log_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add)
        {
            return;
        }

        // Rolar só depois que a lista processou o item novo. Mexer em LogList.Items durante a notificação deixa o
        // ItemsControl "inconsistente com a fonte" (InvalidOperationException).
        Dispatcher.InvokeAsync(() =>
        {
            var n = LogList.Items.Count;
            if (n > 0)
            {
                LogList.ScrollIntoView(LogList.Items[n - 1]);
            }
        }, DispatcherPriority.Background);
    }

    // ============================================================ jog

    private MainViewModel? Main => Window.GetWindow(this)?.DataContext as MainViewModel;

    private CalibrationViewModel? Cal => DataContext as CalibrationViewModel;

    private static int Dir(object sender) =>
        sender is FrameworkElement { Tag: string t } && int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d < 0
            ? -1
            : 1;

    private void Start(object sender)
    {
        if (sender is not Button { IsEnabled: true } || Cal is not { } cal || Main is not { } main)
        {
            return;
        }

        var dir = Dir(sender);
        if (dir > 0 && cal.JogLimitN is null)
        {
            return;   // sem limite válido não carrega
        }

        main.JogStart(dir, cal.JogSpeed, cal.JogLimitN);
    }

    private void Jog_Down(object sender, MouseButtonEventArgs e) => Start(sender);

    private void Jog_Up(object sender, MouseButtonEventArgs e) => Main?.JogStop();

    private void Jog_Lost(object sender, MouseEventArgs e) => Main?.JogStop();

    private void Jog_EnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
        {
            Main?.JogStop();
        }
    }

    private void Jog_TouchDown(object sender, TouchEventArgs e)
    {
        if (sender is Button { IsEnabled: true } b)
        {
            b.CaptureTouch(e.TouchDevice);
            Start(sender);
            e.Handled = true;
        }
    }

    private void Jog_TouchUp(object sender, TouchEventArgs e)
    {
        Main?.JogStop();
        if (sender is Button b)
        {
            b.ReleaseTouchCapture(e.TouchDevice);
        }

        e.Handled = true;
    }

    private void Jog_LostTouch(object sender, TouchEventArgs e) => Main?.JogStop();
}
