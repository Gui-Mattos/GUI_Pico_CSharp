namespace TracaoGui.App;

internal static class Program
{
    /// <summary>Ponto de entrada da aplicação.</summary>
    [STAThread]
    private static void Main()
    {
        // Lê ApplicationHighDpiMode etc. do .csproj e configura os padrões do Windows Forms.
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
