using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace TracaoGui.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // números e datas em português (vírgula decimal) em toda a interface
        var br = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = br;
        CultureInfo.DefaultThreadCurrentUICulture = br;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(br.IetfLanguageTag)));
        base.OnStartup(e);
    }
}
