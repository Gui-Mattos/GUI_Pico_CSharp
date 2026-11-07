using TracaoGui.Core;

namespace TracaoGui.Core.Tests;

/// <summary>Canal falso: guarda o que foi enviado e permite "receber" linhas sem porta serial.</summary>
internal sealed class FakeLink : IPicoLink
{
    public List<string> Sent { get; } = new();
    public bool IsOpen { get; private set; }
    public bool FailOnSend { get; set; }

    public event Action<string>? LineReceived;
    public event Action<string>? Error;

    public void Open(string portName) => IsOpen = true;

    public void Close() => IsOpen = false;

    public void SendLine(string line)
    {
        if (FailOnSend)
        {
            Error?.Invoke("falha simulada");
            throw new IOException("falha simulada");
        }

        lock (Sent)
        {
            Sent.Add(line);
        }
    }

    public void Receive(string line) => LineReceived?.Invoke(line);

    public void Dispose() => Close();
}

public class PicoSessionTests
{
    private static DateTime _t0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static (PicoSession Session, FakeLink Link, Func<DateTime> Now, Action<double> Advance) Create()
    {
        var link = new FakeLink();
        var now = _t0;
        var session = new PicoSession(link, () => now);
        return (session, link, () => now, seconds => now = now.AddSeconds(seconds));
    }

    [Fact]
    public void Telemetry_UpdatesSnapshot()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");

        link.Receive("t=500 ms estado=3 hx711=0 bruto=1000 F=2.000 kgf");

        var s = session.Snapshot;
        Assert.Equal(3, s.State);
        Assert.Equal(1000, s.RawCounts);
        Assert.Equal(2.0, s.ForceKgf!.Value, 6);
        Assert.Equal(2.0 * 9.80665, s.ForceN!.Value, 6);
        Assert.NotNull(s.LastTelemetryUtc);
    }

    [Fact]
    public void StatusLine_FillsStatusFields()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");

        link.Receive("estado 3, fase [parado], abertura de ensaio 100 mm, referenciado, posicao 5.00 mm do zero, garras abertas, FORA da abertura de ensaio");

        var s = session.Snapshot;
        Assert.Equal(100, s.GapMm);
        Assert.True(s.Referenced);
        Assert.Equal(5.0, s.PositionMm!.Value, 6);
        Assert.False(s.GripsClosed);
    }

    [Fact]
    public void Fault_IsRemembered()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");

        link.Receive("FALHA: parada-emergencia");
        link.Receive("motivo: botao");

        Assert.Equal("parada-emergencia", session.Snapshot.LastFault);
        Assert.Equal("botao", session.Snapshot.LastFaultReason);
    }

    [Fact]
    public void Stale_AfterTwoSecondsWithoutTelemetry()
    {
        var (session, link, _, advance) = Create();
        session.Connect("COM10");
        Assert.False(session.IsStale);

        advance(1.5);
        Assert.False(session.IsStale);

        advance(1.0);
        Assert.True(session.IsStale);

        link.Receive("t=500 ms estado=3 hx711=0 bruto=1");
        Assert.False(session.IsStale);
    }

    [Fact]
    public void NotStale_WhenDisconnected()
    {
        var (session, _, _, advance) = Create();
        advance(100);
        Assert.False(session.IsStale);
    }

    [Fact]
    public void Jog_StartSendsCommand_StopSendsJogZero_AndIsIdempotent()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");

        Assert.True(session.StartJog(JogDirection.Plus, 30));
        Assert.True(session.JogActive);
        Assert.Equal("jog + 30", link.Sent[^1]);

        session.StopJogIfActive();
        session.StopJogIfActive();

        Assert.False(session.JogActive);
        Assert.Equal(1, link.Sent.Count(x => x == "jog 0"));
    }

    [Fact]
    public void StopJogIfActive_DoesNothing_WhenNoJog()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");

        session.StopJogIfActive();

        Assert.Empty(link.Sent);
    }

    [Fact]
    public void Disconnect_StopsActiveJogBeforeClosing()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");
        session.StartJog(JogDirection.Minus, 10);

        session.Disconnect();

        Assert.Equal("jog 0", link.Sent[^1]);
        Assert.False(session.IsConnected);
    }

    [Fact]
    public void JogRefusedOrEnded_ClearsJogFlag()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");

        session.StartJog(JogDirection.Plus, 10);
        link.Receive("jog recusado (nao referenciado)");
        Assert.False(session.JogActive);

        session.StartJog(JogDirection.Plus, 10);
        link.Receive("jog encerrado");
        Assert.False(session.JogActive);
    }

    [Fact]
    public void SendStop_SendsJogZeroAndStop()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");

        Assert.True(session.SendStop());

        Assert.Equal(new[] { "jog 0", "stop" }, link.Sent);
    }

    [Fact]
    public void Send_ReturnsFalse_WhenClosedOrWriteFails()
    {
        var (session, link, _, _) = Create();
        Assert.False(session.Send("st"));

        session.Connect("COM10");
        link.FailOnSend = true;
        Assert.False(session.Send("st"));
    }

    [Fact]
    public void Connect_ResetsSnapshot()
    {
        var (session, link, _, _) = Create();
        session.Connect("COM10");
        link.Receive("t=500 ms estado=3 hx711=0 bruto=1");

        session.Disconnect();
        session.Connect("COM10");

        Assert.Null(session.Snapshot.State);
    }
}
