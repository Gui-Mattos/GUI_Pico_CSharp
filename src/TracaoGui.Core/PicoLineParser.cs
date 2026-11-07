using System.Globalization;
using System.Text.RegularExpressions;

namespace TracaoGui.Core;

/// <summary>
/// Interpreta as linhas de texto do firmware (v0.5.1). TODO o conhecimento sobre o formato do texto fica aqui:
/// se uma mensagem do firmware mudar, só este arquivo (e seus testes) muda.
/// Linhas não reconhecidas viram <see cref="UnknownMessage"/>.
/// </summary>
public static class PicoLineParser
{
    private const RegexOptions Opt = RegexOptions.CultureInvariant;
    private const string Num = @"-?\d+(?:\.\d+)?";

    private static readonly Regex Telemetry = new(
        @"^t=(?<t>\d+) ms estado=(?<e>\d+) hx711=(?<h>\d+) bruto=(?<b>-?\d+)(?: F=(?<f>" + Num + @") kgf)?\s*$", Opt);

    private static readonly Regex StateChange = new(@"^estado (?<a>\d+) -> (?<b>\d+)\s*$", Opt);

    private static readonly Regex Status = new(
        @"^estado (?<e>\d+), fase \[(?<p>[^\]]*)\], abertura de ensaio (?<g>\d+) mm, " +
        @"(?<ref>NAO referenciado|referenciado), posicao (?<pos>" + Num + @") mm do zero, " +
        @"garras (?<gr>FECHADAS|abertas), (?<at>na abertura de ensaio|FORA da abertura de ensaio)" +
        @"(?:, erro: (?<err>.*?))?\s*$", Opt);

    private static readonly Regex TestResult = new(
        @"^ENSAIO CONCLUIDO: (?<fim>.+?), Fmax (?<fn>" + Num + @") N \((?<fk>" + Num + @") kgf\), " +
        @"em (?<pos>" + Num + @") mm, queda em (?<drop>" + Num + @") mm, curso (?<trav>" + Num + @") mm\s*$", Opt);

    private static readonly Regex CommandResult = new(@"^comando (?<c>\d+): (?<r>aceito|RECUSADO neste estado)\s*$", Opt);

    private static readonly Regex JogRefused = new(@"^jog recusado \((?<r>.*)\)\s*$", Opt);

    private static readonly Regex Fault = new(@"^FALHA: (?<n>.+?)\s*$", Opt);

    private static readonly Regex FaultReason = new(@"^motivo: (?<r>.+?)\s*$", Opt);

    public static PicoMessage Parse(string line)
    {
        line = line.Trim();

        var m = Telemetry.Match(line);
        if (m.Success)
        {
            return new TelemetryMessage(
                long.Parse(m.Groups["t"].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups["e"].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture),
                long.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture),
                m.Groups["f"].Success ? (double?)D(m, "f") : null);
        }

        m = StateChange.Match(line);
        if (m.Success)
        {
            return new StateChangeMessage(
                int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture));
        }

        m = Status.Match(line);
        if (m.Success)
        {
            return new StatusMessage(
                int.Parse(m.Groups["e"].Value, CultureInfo.InvariantCulture),
                m.Groups["p"].Value,
                int.Parse(m.Groups["g"].Value, CultureInfo.InvariantCulture),
                m.Groups["ref"].Value == "referenciado",
                D(m, "pos"),
                m.Groups["gr"].Value == "FECHADAS",
                m.Groups["at"].Value == "na abertura de ensaio",
                m.Groups["err"].Success ? m.Groups["err"].Value : null);
        }

        m = TestResult.Match(line);
        if (m.Success)
        {
            var fim = m.Groups["fim"].Value;
            return new TestResultMessage(
                fim,
                fim.StartsWith("ruptura", StringComparison.Ordinal),
                D(m, "fn"),
                D(m, "fk"),
                D(m, "pos"),
                D(m, "drop"),
                D(m, "trav"));
        }

        m = CommandResult.Match(line);
        if (m.Success)
        {
            return new CommandResultMessage(
                int.Parse(m.Groups["c"].Value, CultureInfo.InvariantCulture),
                m.Groups["r"].Value == "aceito");
        }

        m = JogRefused.Match(line);
        if (m.Success)
        {
            return new JogRefusedMessage(m.Groups["r"].Value);
        }

        if (line == "jog encerrado")
        {
            return new JogEndedMessage();
        }

        m = Fault.Match(line);
        if (m.Success)
        {
            return new FaultMessage(m.Groups["n"].Value);
        }

        m = FaultReason.Match(line);
        if (m.Success)
        {
            return new FaultReasonMessage(m.Groups["r"].Value);
        }

        return new UnknownMessage(line);
    }

    private static double D(Match m, string group) =>
        double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
}
