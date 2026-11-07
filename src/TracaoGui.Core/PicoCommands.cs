namespace TracaoGui.Core;

/// <summary>Sentido do jog. Mais (+) aumenta a abertura entre as garras e a força; menos (-) diminui.</summary>
public enum JogDirection
{
    Minus = -1,
    Plus = 1,
}

/// <summary>
/// Comandos de texto aceitos pelo firmware de bancada (TRACAO_BENCH_COMMANDS = 1). Só monta as linhas;
/// quem decide se o comando é aceito é a Pico.
/// </summary>
public static class PicoCommands
{
    public const int GapMinMm = 40;
    public const int GapMaxMm = 210;   // firmware v0.6.1: 250 mm no sensor - 30 mm de curso - 10 mm de margem
    public const int JogMinMmMin = 1;
    public const int JogMaxMmMin = 300;

    public const string Status = "st";
    public const string Inputs = "in";
    public const string Ack = "ack";
    public const string Abort = "abort";
    public const string Reference = "ref";
    public const string GotoGap = "goto";
    public const string Clamp = "clamp";
    public const string Test = "test";
    public const string Return = "return";
    public const string OpenGrips = "open";
    public const string Stop = "stop";
    public const string JogStop = "jog 0";

    private static readonly HashSet<string> MotionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "mov", "jog", "ref", "goto", "clamp", "test", "return", "open", "ena",
    };

    /// <summary>Define a abertura de ensaio (apenas guarda o valor; use goto para o carro ir até ela).</summary>
    public static string SetGap(int mm)
    {
        if (mm < GapMinMm || mm > GapMaxMm)
        {
            throw new ArgumentOutOfRangeException(nameof(mm), $"Abertura deve estar entre {GapMinMm} e {GapMaxMm} mm.");
        }

        return $"gap {mm}";
    }

    /// <summary>Inicia o jog. Em modo bancada o firmware repete o jog sozinho até receber <see cref="JogStop"/>.</summary>
    public static string Jog(JogDirection direction, int speedMmMin)
    {
        if (speedMmMin < JogMinMmMin || speedMmMin > JogMaxMmMin)
        {
            throw new ArgumentOutOfRangeException(
                nameof(speedMmMin), $"Velocidade do jog deve estar entre {JogMinMmMin} e {JogMaxMmMin} mm/min.");
        }

        var sign = direction == JogDirection.Plus ? '+' : '-';
        return $"jog {sign} {speedMmMin}";
    }

    /// <summary>
    /// Verdadeiro se a linha pode mover o carro, as garras ou o driver. "jog 0" e "stop" não contam:
    /// parar é sempre permitido.
    /// </summary>
    public static bool IsMotionCommand(string line)
    {
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !MotionWords.Contains(parts[0]))
        {
            return false;
        }

        if (parts[0].Equals("jog", StringComparison.OrdinalIgnoreCase) && parts.Length == 2 && parts[1] == "0")
        {
            return false;
        }

        return true;
    }
}
