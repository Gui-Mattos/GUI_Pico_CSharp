using TracaoGui.Core;

namespace TracaoGui.Core.Tests;

public class PicoLineParserTests
{
    [Fact]
    public void Telemetry_WithForce()
    {
        var m = Assert.IsType<TelemetryMessage>(PicoLineParser.Parse("t=1500 ms estado=3 hx711=0 bruto=-12345 F=1.234 kgf"));
        Assert.Equal(1500, m.TickMs);
        Assert.Equal(3, m.State);
        Assert.Equal(0, m.Hx711Status);
        Assert.Equal(-12345, m.RawCounts);
        Assert.Equal(1.234, m.ForceKgf!.Value, 6);
    }

    [Fact]
    public void Telemetry_WithoutForce_WhenNotCalibrated()
    {
        var m = Assert.IsType<TelemetryMessage>(PicoLineParser.Parse("t=500 ms estado=1 hx711=1 bruto=0"));
        Assert.Null(m.ForceKgf);
    }

    [Fact]
    public void Telemetry_AcceptsTrailingCarriageReturn()
    {
        Assert.IsType<TelemetryMessage>(PicoLineParser.Parse("t=500 ms estado=1 hx711=0 bruto=10\r"));
    }

    [Fact]
    public void StateChange()
    {
        var m = Assert.IsType<StateChangeMessage>(PicoLineParser.Parse("estado 3 -> 4"));
        Assert.Equal(3, m.From);
        Assert.Equal(4, m.To);
    }

    [Fact]
    public void Status_Complete()
    {
        var line = "estado 3, fase [parado], abertura de ensaio 100 mm, referenciado, posicao 12.50 mm do zero, " +
                   "garras abertas, FORA da abertura de ensaio";
        var m = Assert.IsType<StatusMessage>(PicoLineParser.Parse(line));
        Assert.Equal(3, m.State);
        Assert.Equal("parado", m.Phase);
        Assert.Equal(100, m.GapMm);
        Assert.True(m.Referenced);
        Assert.Equal(12.5, m.PositionMm, 6);
        Assert.False(m.GripsClosed);
        Assert.False(m.AtGap);
        Assert.Null(m.Error);
    }

    [Fact]
    public void Status_NotReferencedWithError()
    {
        var line = "estado 8, fase [x], abertura de ensaio 80 mm, NAO referenciado, posicao -3.00 mm do zero, " +
                   "garras FECHADAS, na abertura de ensaio, erro: fim de curso";
        var m = Assert.IsType<StatusMessage>(PicoLineParser.Parse(line));
        Assert.False(m.Referenced);
        Assert.True(m.GripsClosed);
        Assert.True(m.AtGap);
        Assert.Equal(-3.0, m.PositionMm, 6);
        Assert.Equal("fim de curso", m.Error);
    }

    [Fact]
    public void TestResult_Rupture()
    {
        var line = "ENSAIO CONCLUIDO: ruptura, Fmax 250.5 N (25.54 kgf), em 3.20 mm, queda em 3.40 mm, curso 3.50 mm";
        var m = Assert.IsType<TestResultMessage>(PicoLineParser.Parse(line));
        Assert.True(m.Ruptured);
        Assert.Equal(250.5, m.FmaxN, 6);
        Assert.Equal(25.54, m.FmaxKgf, 6);
        Assert.Equal(3.2, m.PositionAtFmaxMm, 6);
        Assert.Equal(3.4, m.PositionAtDropMm, 6);
        Assert.Equal(3.5, m.TravelMm, 6);
    }

    [Theory]
    [InlineData("comando 4: aceito", 4, true)]
    [InlineData("comando 7: RECUSADO neste estado", 7, false)]
    public void CommandResult(string line, int command, bool accepted)
    {
        var m = Assert.IsType<CommandResultMessage>(PicoLineParser.Parse(line));
        Assert.Equal(command, m.Command);
        Assert.Equal(accepted, m.Accepted);
    }

    [Fact]
    public void Jog_RefusedAndEnded()
    {
        var refused = Assert.IsType<JogRefusedMessage>(PicoLineParser.Parse("jog recusado (nao referenciado)"));
        Assert.Equal("nao referenciado", refused.Reason);
        Assert.IsType<JogEndedMessage>(PicoLineParser.Parse("jog encerrado"));
    }

    [Fact]
    public void Fault_AndReason()
    {
        var f = Assert.IsType<FaultMessage>(PicoLineParser.Parse("FALHA: parada-emergencia"));
        Assert.Equal("parada-emergencia", f.Name);
        var r = Assert.IsType<FaultReasonMessage>(PicoLineParser.Parse("motivo: botao pressionado"));
        Assert.Equal("botao pressionado", r.Reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ajuda: comandos...")]
    [InlineData("lixo sem formato")]
    public void Unknown_ForAnythingElse(string line)
    {
        Assert.IsType<UnknownMessage>(PicoLineParser.Parse(line));
    }
}
