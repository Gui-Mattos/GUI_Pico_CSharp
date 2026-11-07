using System.ComponentModel;
using System.Windows;
using TracaoGui.Wpf.ViewModels;

namespace TracaoGui.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
    }

    /// <summary>Janela perdeu o foco (Alt+Tab, outra janela por cima): o jog para, como um botão de homem-morto.</summary>
    private void Window_Deactivated(object? sender, EventArgs e) => _vm.JogStop();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_vm.State == 5)
        {
            var r = MessageBox.Show(
                "Há um ensaio em andamento. Fechar o programa não para a máquina (a Pico conclui o ensaio), mas a curva e o " +
                "resultado não serão gravados aqui.\n\nFechar mesmo assim?",
                "Ensaio em andamento", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (r != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        _vm.Dispose();
    }

    private void CloseToast_Click(object sender, RoutedEventArgs e) => _vm.ToastVisible = false;
}
