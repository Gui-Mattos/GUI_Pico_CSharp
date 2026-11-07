using System.IO;
using System.Text.Json;

namespace TracaoGui.Wpf.Services;

/// <summary>
/// Preferências da tela guardadas entre execuções (%LocalAppData%\TracaoGui\preferencias.json): nome do operador,
/// últimos dados de amostra, abertura, velocidade de jog e porta. Falha de leitura/gravação não impede o uso.
/// </summary>
public sealed class UiPrefs
{
    public string Operator { get; set; } = "";
    public string Material { get; set; } = "";
    public string Direction { get; set; } = "MD";
    public string Width { get; set; } = "15";
    public string Grammage { get; set; } = "";
    public string Thickness { get; set; } = "";
    public string Gap { get; set; } = "180";
    public double JogSpeed { get; set; } = 100;
    public string Port { get; set; } = "";

    private static string PathFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TracaoGui", "preferencias.json");

    public static UiPrefs Load()
    {
        try
        {
            return File.Exists(PathFile)
                ? JsonSerializer.Deserialize<UiPrefs>(File.ReadAllText(PathFile)) ?? new UiPrefs()
                : new UiPrefs();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new UiPrefs();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathFile)!);
            File.WriteAllText(PathFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // preferências são conveniência: ignora
        }
    }
}
