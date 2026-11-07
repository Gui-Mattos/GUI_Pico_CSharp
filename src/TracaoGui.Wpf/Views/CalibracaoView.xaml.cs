using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TracaoGui.Wpf.ViewModels;

namespace TracaoGui.Wpf.Views;

/// <summary>Guia Calibração. A lógica está em CalibrationViewModel; aqui só a senha (PasswordBox) e a rolagem do log.</summary>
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
        if (e.Action == NotifyCollectionChangedAction.Add && LogList.Items.Count > 0)
        {
            LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
        }
    }
}
