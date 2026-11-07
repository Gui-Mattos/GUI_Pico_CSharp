namespace TracaoGui.Core.Protocol;

/// <summary>
/// Sessão do protocolo JSON v1 sobre um <see cref="IPicoLink"/> (porta USB real ou simulador).
/// - Envia o sinal de vida (hb) a cada 250 ms.
/// - Jog com homem-morto: enquanto <see cref="StartJog"/> estiver ativo, reenvia o jog a cada 200 ms; a Pico para o
///   carro sozinha se a renovação parar por 500 ms (cabo removido, programa travado).
/// - Conta amostras perdidas pelo número de sequência.
/// Os eventos são disparados na thread do canal: a tela precisa passar os dados para a thread da interface.
/// A tela não é proteção: a parada de emergência física continua valendo.
/// </summary>
public sealed class ProtocolSession : IDisposable
{
    public const int HeartbeatPeriodMs = 250;
    public const int JogRenewPeriodMs = 200;

    private readonly IPicoLink _link;
    private readonly object _lock = new();
    private readonly Timer _heartbeat;
    private readonly Timer _jogTimer;
    private uint _nextId = 1;
    private int _jogDir;
    private double _jogSpeed;
    private uint? _lastSeq;
    private bool _running;

    public ProtocolSession(IPicoLink link)
    {
        _link = link;
        _link.LineReceived += OnLine;
        _link.Error += msg => LinkError?.Invoke(msg);
        _heartbeat = new Timer(_ => SendHeartbeat(), null, Timeout.Infinite, Timeout.Infinite);
        _jogTimer = new Timer(_ => RenewJog(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public event Action<PicoJsonMessage>? MessageReceived;
    public event Action<string>? TextLineReceived;
    public event Action<string>? LinkError;

    public IPicoLink Link => _link;
    public bool IsOpen => _link.IsOpen;
    public HelloMsg? Hello { get; private set; }
    public long SamplesReceived { get; private set; }
    public long SamplesLost { get; private set; }
    public bool IsJogging => _jogDir != 0;

    public void Open(string portName)
    {
        _link.Open(portName);
        lock (_lock)
        {
            _running = true;
            _lastSeq = null;
            SamplesReceived = 0;
            SamplesLost = 0;
            Hello = null;
        }

        _heartbeat.Change(0, HeartbeatPeriodMs);
        Send(JsonCommands.Hello);
    }

    public void Close()
    {
        StopJog();
        lock (_lock)
        {
            _running = false;
        }

        _heartbeat.Change(Timeout.Infinite, Timeout.Infinite);
        _link.Close();
    }

    /// <summary>Envia um comando simples (ref, clamp, test...). Devolve o id, ou 0 se não foi enviado.</summary>
    public uint Send(string command) => SendRaw(id => JsonCommands.Command(id, command));

    public uint SendGap(int mm) => SendRaw(id => JsonCommands.Gap(id, mm));

    /// <summary>Comando do CLI de calibração pela USB (firmware v0.6.2). A resposta em texto chega por TextLineReceived.</summary>
    public uint SendCal(string line, long? unixTs = null) => SendRaw(id => JsonCommands.Cal(id, line, unixTs));

    /// <summary>Inicia ou troca o sentido do jog. A renovação a cada 200 ms fica a cargo da sessão.</summary>
    public void StartJog(int direction, double mmPerMin)
    {
        lock (_lock)
        {
            _jogDir = direction >= 0 ? 1 : -1;
            _jogSpeed = mmPerMin;
        }

        RenewJog();
        _jogTimer.Change(JogRenewPeriodMs, JogRenewPeriodMs);
    }

    /// <summary>Solta o jog. Seguro chamar várias vezes.</summary>
    public void StopJog()
    {
        bool was;
        lock (_lock)
        {
            was = _jogDir != 0;
            _jogDir = 0;
        }

        _jogTimer.Change(Timeout.Infinite, Timeout.Infinite);
        if (was)
        {
            Send(JsonCommands.JogStop);
        }
    }

    private void RenewJog()
    {
        int dir;
        double v;
        lock (_lock)
        {
            dir = _jogDir;
            v = _jogSpeed;
        }

        if (dir != 0)
        {
            SendRaw(id => JsonCommands.Jog(id, dir, v));
        }
    }

    private void SendHeartbeat()
    {
        bool running;
        lock (_lock)
        {
            running = _running;
        }

        if (running)
        {
            SendRaw(JsonCommands.Heartbeat);
        }
    }

    private uint SendRaw(Func<uint, string> build)
    {
        uint id;
        lock (_lock)
        {
            if (!_running || !_link.IsOpen)
            {
                return 0;
            }

            id = _nextId++;
        }

        try
        {
            _link.SendLine(build(id));
            return id;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or UnauthorizedAccessException)
        {
            LinkError?.Invoke("Falha ao enviar: " + ex.Message);
            return 0;
        }
    }

    private void OnLine(string line)
    {
        var msg = PicoJsonParser.Parse(line);
        if (msg == null)
        {
            TextLineReceived?.Invoke(line);
            return;
        }

        switch (msg)
        {
            case SampleMsg s:
                lock (_lock)
                {
                    SamplesReceived++;
                    if (_lastSeq is uint last && s.Seq > last + 1)
                    {
                        SamplesLost += s.Seq - last - 1;
                    }

                    _lastSeq = s.Seq;
                }

                break;
            case HelloMsg h:
                Hello = h;
                lock (_lock)
                {
                    _lastSeq = null;   // a Pico reiniciou ou acabou de conectar: a sequência recomeça
                }

                break;
        }

        MessageReceived?.Invoke(msg);
    }

    public void Dispose()
    {
        Close();
        _heartbeat.Dispose();
        _jogTimer.Dispose();
        _link.Dispose();
    }
}
