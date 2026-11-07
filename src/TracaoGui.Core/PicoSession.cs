namespace TracaoGui.Core;

/// <summary>
/// Liga o canal (<see cref="IPicoLink"/>) ao modelo da máquina: interpreta as linhas, mantém o
/// <see cref="MachineSnapshot"/>, controla o jog e detecta falta de dados. Não conhece nenhuma tela.
/// Os eventos são disparados em thread secundária.
/// </summary>
public sealed class PicoSession : IDisposable
{
    /// <summary>Sem telemetria por mais que isto (a Pico envia uma a cada 500 ms) = sem comunicação.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(2);

    private readonly IPicoLink _link;
    private readonly Func<DateTime> _utcNow;
    private readonly object _lock = new();
    private MachineSnapshot _snapshot = new();
    private DateTime _connectedUtc;
    private bool _jogActive;

    public PicoSession(IPicoLink link, Func<DateTime>? utcNow = null)
    {
        _link = link;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _link.LineReceived += OnLine;
        _link.Error += OnLinkError;
    }

    /// <summary>Linha recebida, sem interpretação (para o log).</summary>
    public event Action<string>? LineReceived;

    /// <summary>Linha enviada (para o log).</summary>
    public event Action<string>? LineSent;

    /// <summary>Linha já interpretada.</summary>
    public event Action<PicoMessage>? MessageReceived;

    /// <summary>Erro de porta repassado do canal.</summary>
    public event Action<string>? LinkError;

    public bool IsConnected => _link.IsOpen;

    public MachineSnapshot Snapshot
    {
        get
        {
            lock (_lock)
            {
                return _snapshot;
            }
        }
    }

    public bool JogActive
    {
        get
        {
            lock (_lock)
            {
                return _jogActive;
            }
        }
    }

    /// <summary>Tempo desde a última telemetria; nulo se ainda não chegou nenhuma.</summary>
    public TimeSpan? TelemetryAge
    {
        get
        {
            var last = Snapshot.LastTelemetryUtc;
            return last == null ? null : _utcNow() - last.Value;
        }
    }

    /// <summary>Conectado, mas sem telemetria recente.</summary>
    public bool IsStale
    {
        get
        {
            if (!IsConnected)
            {
                return false;
            }

            DateTime reference;
            lock (_lock)
            {
                reference = _snapshot.LastTelemetryUtc ?? _connectedUtc;
            }

            return _utcNow() - reference > StaleAfter;
        }
    }

    public void Connect(string portName)
    {
        lock (_lock)
        {
            _snapshot = new MachineSnapshot();
            _jogActive = false;
            _connectedUtc = _utcNow();
        }

        _link.Open(portName);
    }

    /// <summary>Se houver jog em andamento, manda "jog 0" antes de fechar a porta.</summary>
    public void Disconnect()
    {
        StopJogIfActive();
        _link.Close();
    }

    /// <summary>Envia uma linha. Devolve falso se a porta está fechada ou a escrita falhou.</summary>
    public bool Send(string line)
    {
        if (!_link.IsOpen)
        {
            return false;
        }

        try
        {
            _link.SendLine(line);
        }
        catch (Exception)
        {
            return false; // o canal já avisou pelo evento Error, quando era falha de porta
        }

        LineSent?.Invoke(line);
        return true;
    }

    public bool StartJog(JogDirection direction, int speedMmMin)
    {
        var command = PicoCommands.Jog(direction, speedMmMin);
        if (!Send(command))
        {
            return false;
        }

        lock (_lock)
        {
            _jogActive = true;
        }

        return true;
    }

    public bool StopJog()
    {
        lock (_lock)
        {
            _jogActive = false;
        }

        return Send(PicoCommands.JogStop);
    }

    /// <summary>Idempotente: só envia "jog 0" se um jog foi iniciado por esta sessão.</summary>
    public void StopJogIfActive()
    {
        if (JogActive)
        {
            StopJog();
        }
    }

    /// <summary>Botão PARAR: "jog 0" e "stop". Não substitui a parada de emergência física.</summary>
    public bool SendStop()
    {
        var jogOk = StopJog();
        var stopOk = Send(PicoCommands.Stop);
        return jogOk && stopOk;
    }

    private void OnLine(string line)
    {
        LineReceived?.Invoke(line);
        var message = PicoLineParser.Parse(line);
        var now = _utcNow();

        lock (_lock)
        {
            _snapshot = Apply(_snapshot, message, now);
            if (message is JogRefusedMessage || message is JogEndedMessage)
            {
                _jogActive = false;
            }
        }

        MessageReceived?.Invoke(message);
    }

    private void OnLinkError(string text) => LinkError?.Invoke(text);

    private static MachineSnapshot Apply(MachineSnapshot s, PicoMessage message, DateTime now) => message switch
    {
        TelemetryMessage t => s with
        {
            State = t.State,
            Hx711Status = t.Hx711Status,
            RawCounts = t.RawCounts,
            ForceKgf = t.ForceKgf,
            LastTelemetryUtc = now,
        },
        StateChangeMessage c => s with { State = c.To },
        StatusMessage st => s with
        {
            State = st.State,
            Phase = st.Phase,
            GapMm = st.GapMm,
            Referenced = st.Referenced,
            PositionMm = st.PositionMm,
            GripsClosed = st.GripsClosed,
            AtGap = st.AtGap,
            StatusError = st.Error,
        },
        FaultMessage f => s with { LastFault = f.Name },
        FaultReasonMessage r => s with { LastFaultReason = r.Reason },
        TestResultMessage tr => s with { LastTestResult = tr },
        _ => s,
    };

    public void Dispose()
    {
        _link.LineReceived -= OnLine;
        _link.Error -= OnLinkError;
        _link.Dispose();
    }
}
