using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TracaoGui.Core;
using TracaoGui.Core.Protocol;
using TracaoGui.Core.Results;
using TracaoGui.Wpf.Controls;
using TracaoGui.Wpf.Services;

namespace TracaoGui.Wpf.ViewModels;

/// <summary>
/// Tela principal. Recebe as mensagens do protocolo JSON v1 numa fila (thread do canal) e aplica na thread da
/// interface a cada 33 ms. A lógica de segurança é da Pico: aqui os botões só ficam habilitados quando o firmware
/// aceitaria o comando, para guiar o operador; o firmware recusa o resto com um ack.
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    public const string SimulatorPort = "Simulador";
    private const double GapTolMm = 0.05;
    private const double FaultJogMax = 60;

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Brush LiveStroke = Frozen(Color.FromRgb(0x16, 0x37, 0x69));
    private static readonly Brush LiveFill = FrozenGradient();

    private readonly ConcurrentQueue<object> _inbox = new();
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly UiPrefs _prefs;
    private readonly Stopwatch _testClock = new();
    private readonly List<CurvePoint> _curveMm = new();
    private readonly List<Point> _livePts = new();
    private readonly ChartSeries _liveSeries;

    private ProtocolSession? _session;
    private SimulatedPicoLink? _sim;
    private StatusMsg? _st;
    private DateTime _connectedUtc;
    private DateTime _lastStatusUtc;
    private int _gapMin = 40;
    private int _gapMax = 210;
    private HelloMsg? _hello;
    private bool _testActive;
    private SampleInfo? _testSample;
    private int _testGap;
    private double? _lastForce;
    private int _lastRaw;
    private double _liveFmax;
    private double _liveD;
    private bool _curveDirty;
    private uint? _finalTestMs;
    private uint? _stTestMs;
    private long _stTestAt;

    public MainViewModel()
    {
        _prefs = UiPrefs.Load();
        _operator = _prefs.Operator;
        _material = _prefs.Material;
        _direction = _prefs.Direction is "MD" or "CD" ? _prefs.Direction : "MD";
        _widthText = _prefs.Width;
        _grammageText = _prefs.Grammage;
        _thicknessText = _prefs.Thickness;
        _gapInput = _prefs.Gap;
        _jogSpeed = JogSpeeds.MinBy(v => Math.Abs(v - _prefs.JogSpeed));

        _liveSeries = new ChartSeries(_livePts, LiveStroke, 2.4, LiveFill);
        LiveCurves = new List<ChartSeries> { _liveSeries };

        var (results, db) = CreateResults();
        Results = results;
        Results.LoadToday();
        Calibration = new CalibrationViewModel(
            (line, ts) => _session != null && _session.SendCal(line, ts) != 0,
            () => _session != null && _session.Send(JsonCommands.CalInfo) != 0,
            () => Ready && State is 0 or 1 or 3 or 6 or 8 && !_st!.Moving,
            () => Operator,
            () => _hello?.Firmware,
            db);
        _sampleId = SuggestNextId(Results.Rows.FirstOrDefault()?.SampleId) ?? "A-01";

        Inputs = new ObservableCollection<InputRow>
        {
            new InputRow("Sensor de referência", "Define o zero do carro", "detectado", "livre", Tone.Accent, Tone.Neutral),
            new InputRow("Fim de curso mínimo", "NF: fio rompido também aciona", "acionado", "livre", Tone.Critical, Tone.Ok),
            new InputRow("Fim de curso máximo", "NF: fio rompido também aciona", "acionado", "livre", Tone.Critical, Tone.Ok),
            new InputRow("Parada de emergência", "Corta os pulsos do motor", "ACIONADA", "liberada", Tone.Critical, Tone.Ok),
        };

        ConnectCommand = new RelayCommand(ToggleConnection, () => IsConnected || !string.IsNullOrEmpty(SelectedPort));
        RefreshPortsCommand = new RelayCommand(RefreshPorts, () => !IsConnected);
        RefCommand = new RelayCommand(() => Send(JsonCommands.Reference), CanRef);
        GotoCommand = new RelayCommand(() => Send(JsonCommands.GotoGap), CanGoto);
        ApplyGapCommand = new RelayCommand(ApplyGap, CanApplyGap);
        ClampCommand = new RelayCommand(() => Send(JsonCommands.Clamp), CanClamp);
        TestCommand = new RelayCommand(() => Send(JsonCommands.Test), () => Ready && State == 4 && SampleValid);
        AbortCommand = new RelayCommand(() => Send(JsonCommands.Abort),
            () => Ready && (State is 2 or 4 or 5 or 7 || (State == 3 && _st!.Moving)));
        ReturnCommand = new RelayCommand(() => Send(JsonCommands.Return), CanReturn);
        OpenCommand = new RelayCommand(() => Send(JsonCommands.OpenGrips), () => Ready && State is 1 or 3 or 6 && _st!.GripsClosed);
        AckCommand = new RelayCommand(() => Send(JsonCommands.Ack), () => Ready && State == 8);
        TareCommand = new RelayCommand(() => Send(JsonCommands.Tare), CanTare);
        ShowResultsCommand = new RelayCommand(() => IsResultsTab = true);

        _uiTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _uiTimer.Tick += (_, _) => Pump();
        _uiTimer.Start();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastVisible = false;
        };
        RefreshPorts();
        ValidateSample();
        ResetMachineView();
    }

    // ======================================================================== conexão

    public ObservableCollection<string> Ports { get; } = new();

    private string? _selectedPort;
    public string? SelectedPort
    {
        get => _selectedPort;
        set => Set(ref _selectedPort, value);
    }

    private bool _isConnected;
    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (Set(ref _isConnected, value))
            {
                OnPropertyChanged(nameof(ConnectText));
                OnPropertyChanged(nameof(CanChoosePort));
            }
        }
    }

    public bool CanChoosePort => !IsConnected;
    public string ConnectText => IsConnected ? "Desconectar" : "Conectar";

    private bool _isSimulator;
    public bool IsSimulator
    {
        get => _isSimulator;
        private set => Set(ref _isSimulator, value);
    }

    private string _connectionText = "Desconectado";
    public string ConnectionText
    {
        get => _connectionText;
        private set => Set(ref _connectionText, value);
    }

    private Tone _connectionTone = Tone.Neutral;
    public Tone ConnectionTone
    {
        get => _connectionTone;
        private set => Set(ref _connectionTone, value);
    }

    private string _firmwareText = "";
    public string FirmwareText
    {
        get => _firmwareText;
        private set => Set(ref _firmwareText, value);
    }

    private bool _simEmergency;
    /// <summary>Só no simulador: aciona a "parada de emergência" para treinar o tratamento de falha.</summary>
    public bool SimEmergency
    {
        get => _simEmergency;
        set
        {
            if (Set(ref _simEmergency, value))
            {
                _sim?.SetEmergency(value);
            }
        }
    }

    // ======================================================================== navegação

    // 0 = Ensaio, 1 = Resultados, 2 = Calibração. Os RadioButtons ligam um bool por guia: "true" escolhe a guia;
    // "false" só volta ao Ensaio se for a guia atual (o WPF desmarca a antiga depois de marcar a nova).
    private int _tab;

    private void SetTab(int tab, bool value)
    {
        var next = value ? tab : (_tab == tab ? 0 : _tab);
        if (next == _tab)
        {
            return;
        }

        if (_tab == 2)
        {
            Calibration.Lock();   // sair da guia Calibração pede a senha de novo
        }

        _tab = next;
        OnPropertyChanged(nameof(IsEnsaioTab));
        OnPropertyChanged(nameof(IsResultsTab));
        OnPropertyChanged(nameof(IsCalibrationTab));
    }

    public bool IsResultsTab
    {
        get => _tab == 1;
        set => SetTab(1, value);
    }

    public bool IsEnsaioTab
    {
        get => _tab == 0;
        set => SetTab(0, value);
    }

    public bool IsCalibrationTab
    {
        get => _tab == 2;
        set => SetTab(2, value);
    }

    public CalibrationViewModel Calibration { get; }

    public ResultsViewModel Results { get; }

    // ======================================================================== máquina

    private int _state = -1;
    public int State
    {
        get => _state;
        private set => Set(ref _state, value);
    }

    private string _stateName = "Desconectado";
    public string StateName
    {
        get => _stateName;
        private set => Set(ref _stateName, value);
    }

    private Tone _stateTone = Tone.Neutral;
    public Tone StateTone
    {
        get => _stateTone;
        private set => Set(ref _stateTone, value);
    }

    private string _phaseText = "—";
    public string PhaseText
    {
        get => _phaseText;
        private set => Set(ref _phaseText, value);
    }

    private bool _isMoving;
    public bool IsMoving
    {
        get => _isMoving;
        private set => Set(ref _isMoving, value);
    }

    private string _movingText = "—";
    public string MovingText
    {
        get => _movingText;
        private set => Set(ref _movingText, value);
    }

    private string _gripsText = "—";
    public string GripsText
    {
        get => _gripsText;
        private set => Set(ref _gripsText, value);
    }

    private string _referencedText = "—";
    public string ReferencedText
    {
        get => _referencedText;
        private set => Set(ref _referencedText, value);
    }

    private string _picoLinkText = "—";
    /// <summary>O que a Pico enxerga: se está recebendo o sinal de vida (hb) da GUI.</summary>
    public string PicoLinkText
    {
        get => _picoLinkText;
        private set => Set(ref _picoLinkText, value);
    }

    private bool _hasFault;
    public bool HasFault
    {
        get => _hasFault;
        private set => Set(ref _hasFault, value);
    }

    private string _faultText = "";
    public string FaultText
    {
        get => _faultText;
        private set => Set(ref _faultText, value);
    }

    public ObservableCollection<InputRow> Inputs { get; }

    private string _loadCellText = "—";
    public string LoadCellText
    {
        get => _loadCellText;
        private set => Set(ref _loadCellText, value);
    }

    private Tone _loadCellTone = Tone.Neutral;
    public Tone LoadCellTone
    {
        get => _loadCellTone;
        private set => Set(ref _loadCellTone, value);
    }

    private string _calibratedText = "—";
    public string CalibratedText
    {
        get => _calibratedText;
        private set => Set(ref _calibratedText, value);
    }

    private string _tareText = "—";
    /// <summary>Força descontada pela tara atual. A tara fica só na RAM da Pico: some ao religar a placa.</summary>
    public string TareText
    {
        get => _tareText;
        private set => Set(ref _tareText, value);
    }

    private string _rawText = "—";
    public string RawText
    {
        get => _rawText;
        private set => Set(ref _rawText, value);
    }

    // ======================================================================== medidas

    private string _forceText = "—";
    public string ForceText
    {
        get => _forceText;
        private set => Set(ref _forceText, value);
    }

    private string _fmaxText = "Fmax —";
    public string FmaxText
    {
        get => _fmaxText;
        private set => Set(ref _fmaxText, value);
    }

    private string _strainText = "—";
    public string StrainText
    {
        get => _strainText;
        private set => Set(ref _strainText, value);
    }

    private string _displacementText = "δ —";
    public string DisplacementText
    {
        get => _displacementText;
        private set => Set(ref _displacementText, value);
    }

    private string _testTimeText = "00:00,0";
    public string TestTimeText
    {
        get => _testTimeText;
        private set => Set(ref _testTimeText, value);
    }

    private string _testSpeedText = "a 20 mm/min";
    public string TestSpeedText
    {
        get => _testSpeedText;
        private set => Set(ref _testSpeedText, value);
    }

    private string _gapText = "—";
    /// <summary>Abertura atual entre as garras (ref_open_mm + x), ao vivo.</summary>
    public string GapText
    {
        get => _gapText;
        private set => Set(ref _gapText, value);
    }

    private string _gapSetText = "definida —";
    public string GapSetText
    {
        get => _gapSetText;
        private set => Set(ref _gapSetText, value);
    }

    private string _gapSetValue = "—";
    /// <summary>Abertura de ensaio que está valendo na Pico (gap_set).</summary>
    public string GapSetValue
    {
        get => _gapSetValue;
        private set => Set(ref _gapSetValue, value);
    }

    public List<ChartSeries> LiveCurves { get; }

    private int _chartVersion;
    public int ChartVersion
    {
        get => _chartVersion;
        private set => Set(ref _chartVersion, value);
    }

    private string _chartCaption = "Aguardando o ensaio";
    public string ChartCaption
    {
        get => _chartCaption;
        private set => Set(ref _chartCaption, value);
    }

    // ======================================================================== amostra

    private string _operator;
    public string Operator
    {
        get => _operator;
        set
        {
            if (Set(ref _operator, value))
            {
                ValidateSample();
            }
        }
    }

    private string _sampleId;
    public string SampleId
    {
        get => _sampleId;
        set
        {
            if (Set(ref _sampleId, value))
            {
                ValidateSample();
            }
        }
    }

    private string _material;
    public string Material
    {
        get => _material;
        set => Set(ref _material, value);
    }

    public string[] Directions { get; } = { "MD", "CD" };

    private string _direction;
    /// <summary>MD = sentido de fabricação (máquina); CD = transversal.</summary>
    public string Direction
    {
        get => _direction;
        set => Set(ref _direction, value);
    }

    private string _widthText;
    public string WidthText
    {
        get => _widthText;
        set
        {
            if (Set(ref _widthText, value))
            {
                ValidateSample();
            }
        }
    }

    private string _grammageText;
    public string GrammageText
    {
        get => _grammageText;
        set
        {
            if (Set(ref _grammageText, value))
            {
                ValidateSample();
            }
        }
    }

    private string _thicknessText;
    public string ThicknessText
    {
        get => _thicknessText;
        set
        {
            if (Set(ref _thicknessText, value))
            {
                ValidateSample();
            }
        }
    }

    private string _sampleError = "";
    public string SampleError
    {
        get => _sampleError;
        private set => Set(ref _sampleError, value);
    }

    private bool _sampleValid;
    public bool SampleValid
    {
        get => _sampleValid;
        private set => Set(ref _sampleValid, value);
    }

    private bool _canEditSample = true;
    /// <summary>Os dados da amostra ficam travados entre fixar e o fim do ensaio (eles vão para o registro).</summary>
    public bool CanEditSample
    {
        get => _canEditSample;
        private set => Set(ref _canEditSample, value);
    }

    // ======================================================================== abertura e jog

    private string _gapInput;
    public string GapInput
    {
        get => _gapInput;
        set
        {
            if (Set(ref _gapInput, value))
            {
                OnPropertyChanged(nameof(GapInputError));
            }
        }
    }

    public string GapInputError => TryInt(_gapInput, out var mm) && mm >= _gapMin && mm <= _gapMax
        ? ""
        : $"Use um inteiro de {_gapMin} a {_gapMax} mm.";

    public double[] JogSpeeds { get; } = { 10, 30, 60, 100, 150, 300 };

    private double _jogSpeed;
    public double JogSpeed
    {
        get => _jogSpeed;
        set => Set(ref _jogSpeed, value);
    }

    private bool _isJogging;
    public bool IsJogging
    {
        get => _isJogging;
        private set => Set(ref _isJogging, value);
    }

    public bool CanJog => Ready && State is 3 or 8 && !(State == 3 && _st!.Moving && !IsJogging);

    // ======================================================================== orientação, avisos e rodapé

    private string _nextStep = "";
    /// <summary>Passo sugerido ("ref", "goto", "clamp", "test", "return", "open", "ack"): o botão fica em destaque.</summary>
    public string NextStep
    {
        get => _nextStep;
        private set => Set(ref _nextStep, value);
    }

    private string _nextHint = "Conecte à Pico ou ao simulador.";
    public string NextHint
    {
        get => _nextHint;
        private set => Set(ref _nextHint, value);
    }

    private string _toastText = "";
    public string ToastText
    {
        get => _toastText;
        private set => Set(ref _toastText, value);
    }

    private Tone _toastTone = Tone.Neutral;
    public Tone ToastTone
    {
        get => _toastTone;
        private set => Set(ref _toastTone, value);
    }

    private bool _toastVisible;
    public bool ToastVisible
    {
        get => _toastVisible;
        set => Set(ref _toastVisible, value);
    }

    private bool _toastHasAction;
    /// <summary>O aviso de ensaio concluído oferece "Ver resultados".</summary>
    public bool ToastHasAction
    {
        get => _toastHasAction;
        private set => Set(ref _toastHasAction, value);
    }

    private string _samplesText = "";
    public string SamplesText
    {
        get => _samplesText;
        private set => Set(ref _samplesText, value);
    }

    private string _lastLogText = "";
    /// <summary>Última linha de texto (log do firmware) recebida na porta.</summary>
    public string LastLogText
    {
        get => _lastLogText;
        private set => Set(ref _lastLogText, value);
    }

    // ======================================================================== comandos

    public RelayCommand ConnectCommand { get; }
    public RelayCommand RefreshPortsCommand { get; }
    public RelayCommand RefCommand { get; }
    public RelayCommand GotoCommand { get; }
    public RelayCommand ApplyGapCommand { get; }
    public RelayCommand ClampCommand { get; }
    public RelayCommand TestCommand { get; }
    public RelayCommand AbortCommand { get; }
    public RelayCommand ReturnCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand AckCommand { get; }
    public RelayCommand TareCommand { get; }
    public RelayCommand ShowResultsCommand { get; }

    /// <summary>Conectado e com pelo menos um status recebido.</summary>
    private bool Ready => IsConnected && _st != null;

    private bool AtGap => _st is { Referenced: true, GapMm: double g } && Math.Abs(g - _st.GapSetMm) <= GapTolMm;

    private bool CanRef() => Ready && State is 1 or 3 && !_st!.GripsClosed && _st.Faults == 0 && !_st.Moving;

    private bool CanGoto() => Ready && State == 3 && _st!.Referenced && !_st.GripsClosed && !_st.Moving && !AtGap;

    private bool CanApplyGap() => Ready && State is 1 or 3 or 6 && !_st!.Moving && GapInputError.Length == 0 &&
                                  TryInt(_gapInput, out var mm) && mm != _st.GapSetMm;

    private bool CanClamp() => Ready && State == 3 && !_st!.Moving && !_st.GripsClosed && AtGap && SampleValid;

    /// <summary>
    /// Mesmas condições que o firmware confere (app/tare_guard): NÃO REF, PRONTO ou CONCLUÍDO, carro parado, garras
    /// abertas, célula calibrada e leitor OK. A faixa de 4 % só a Pico confere (recusa explicada no aviso).
    /// </summary>
    private bool CanTare() => Ready && State is 1 or 3 or 6 && !_st!.Moving && !_st.GripsClosed && _st.Calibrated &&
                              _st.LoadCellStatus == 0;

    private bool CanReturn() => Ready && !_st!.Moving && (State == 6 || (State is 1 or 3 && _st.Referenced && !AtGap));

    private void Send(string command)
    {
        if (_session == null)
        {
            return;
        }

        if (_session.Send(command) == 0)
        {
            ShowToast("Comando não enviado: a porta não está aberta.", Tone.Critical);
        }
    }

    private void ApplyGap()
    {
        if (_session != null && TryInt(_gapInput, out var mm))
        {
            _session.SendGap(mm);
            _prefs.Gap = _gapInput;
        }
    }

    /// <summary>Botão de jog pressionado (segurar). Chamado pela tela.</summary>
    public void JogStart(int direction) => JogStart(direction, null, null);

    /// <summary>
    /// Jog com velocidade própria e limite de força (guia Calibração: célula de referência entre as garras, corrente
    /// muito rígida). Afastando, o jog para sozinho quando a força passa de <paramref name="limitN"/>.
    /// </summary>
    public void JogStart(int direction, double? speed, double? limitN)
    {
        if (_session == null || !CanJog)
        {
            return;
        }

        _jogLimitN = direction > 0 ? limitN : null;
        if (_jogLimitN is double lim && _lastForce is double f && f >= lim)
        {
            ShowToast($"Força acima do limite do jog ({lim:F1} N): só é possível aproximar.", Tone.Warn);
            return;
        }

        var wanted = speed ?? JogSpeed;
        var v = State == 8 ? Math.Min(wanted, FaultJogMax) : wanted;
        _session.StartJog(direction, v);
        IsJogging = true;
    }

    private double? _jogLimitN;

    /// <summary>Botão solto, ponteiro saiu, janela perdeu o foco: sempre para.</summary>
    public void JogStop()
    {
        if (!IsJogging)
        {
            return;
        }

        _session?.StopJog();
        IsJogging = false;
        _jogLimitN = null;
    }

    // ======================================================================== conexão

    private void RefreshPorts()
    {
        var keep = SelectedPort ?? _prefs.Port;
        Ports.Clear();
        Ports.Add(SimulatorPort);
        try
        {
            foreach (var p in SerialPicoLink.ListPorts())
            {
                Ports.Add(p);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            ShowToast("Não foi possível listar as portas: " + ex.Message, Tone.Warn);
        }

        SelectedPort = Ports.Contains(keep) ? keep : Ports.Count > 1 ? Ports[1] : SimulatorPort;
    }

    private void ToggleConnection()
    {
        if (IsConnected)
        {
            Disconnect("Desconectado.");
            return;
        }

        var port = SelectedPort;
        if (string.IsNullOrEmpty(port))
        {
            return;
        }

        IPicoLink link;
        if (port == SimulatorPort)
        {
            _sim = new SimulatedPicoLink();
            link = _sim;
        }
        else
        {
            _sim = null;
            link = new SerialPicoLink();
        }

        var session = new ProtocolSession(link);
        session.MessageReceived += m => _inbox.Enqueue(m);
        session.TextLineReceived += t => _inbox.Enqueue(new TextLine(t));
        session.LinkError += e => _inbox.Enqueue(new LinkFailure(e));
        try
        {
            session.Open(port == SimulatorPort ? SimulatedPicoLink.PortName : port);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            session.Dispose();
            _sim = null;
            ShowToast($"Não foi possível abrir {port}: {ex.Message}", Tone.Critical);
            return;
        }

        _session = session;
        _prefs.Port = port;
        _connectedUtc = DateTime.UtcNow;
        IsSimulator = _sim != null;
        SimEmergency = false;
        IsConnected = true;
        Calibration.IsConnected = true;
        ConnectionText = "Aguardando a Pico…";
        ConnectionTone = Tone.Accent;
        NextHint = "Aguardando o primeiro status da Pico.";
    }

    private void Disconnect(string reason, Tone tone = Tone.Neutral)
    {
        IsJogging = false;
        var s = _session;
        _session = null;
        _sim = null;
        try
        {
            s?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            // a porta já pode ter sumido (cabo removido)
        }

        IsConnected = false;
        Calibration.IsConnected = false;
        IsSimulator = false;
        _simEmergency = false;
        OnPropertyChanged(nameof(SimEmergency));
        while (_inbox.TryDequeue(out _))
        {
        }

        ResetMachineView();
        if (tone != Tone.Neutral)
        {
            ShowToast(reason, tone);
        }

        CommandManager.InvalidateRequerySuggested();
    }

    private void ResetMachineView()
    {
        _st = null;
        State = -1;
        StateName = "Desconectado";
        StateTone = Tone.Neutral;
        PhaseText = "—";
        IsMoving = false;
        MovingText = "—";
        GripsText = "—";
        ReferencedText = "—";
        PicoLinkText = "—";
        HasFault = false;
        FaultText = "";
        LoadCellText = "—";
        LoadCellTone = Tone.Neutral;
        CalibratedText = "—";
        TareText = "—";
        RawText = "—";
        GapText = "—";
        GapSetText = "definida —";
        GapSetValue = "—";
        ForceText = "—";
        ConnectionText = "Desconectado";
        ConnectionTone = Tone.Neutral;
        FirmwareText = "";
        _hello = null;
        SamplesText = "";
        foreach (var i in Inputs ?? Enumerable.Empty<InputRow>())
        {
            i.Active = false;
        }

        _lastForce = null;
        if (_testActive)
        {
            // o ensaio continua na Pico (autoridade local); a GUI perde a curva a partir daqui
            _testActive = false;
            _testClock.Stop();
            ChartCaption = "Conexão perdida durante o ensaio: o resultado fica só na Pico";
        }

        UpdateGuidance();
    }

    // ======================================================================== recepção

    private sealed record TextLine(string Text);

    private sealed record LinkFailure(string Message);

    private void Pump()
    {
        var statusSeen = false;
        for (var n = 0; n < 4000 && _inbox.TryDequeue(out var item); n++)
        {
            switch (item)
            {
                case SampleMsg s:
                    OnSample(s);
                    break;
                case StatusMsg st:
                    OnStatus(st);
                    statusSeen = true;
                    break;
                case StateEventMsg e:
                    OnState(e.To);
                    statusSeen = true;
                    break;
                case FaultEventMsg f:
                    ShowToast("Falha: " + FaultLabel(f), Tone.Critical);
                    break;
                case ResultMsg r:
                    OnResult(r);
                    break;
                case AckMsg a:
                    OnAck(a);
                    break;
                case HelloMsg h:
                    OnHello(h);
                    break;
                case TextLine t:
                    LastLogText = t.Text.Length > 140 ? t.Text[..140] + "…" : t.Text;
                    Calibration.OnText(t.Text);
                    break;
                case CalInfoMsg ci:
                    Calibration.OnInfo(ci);
                    break;
                case LinkFailure lf:
                    Disconnect("Conexão perdida: " + lf.Message, Tone.Critical);
                    return;
            }
        }

        RefreshLive();
        Calibration.Tick(IsCalibrationTab);
        if (statusSeen)
        {
            UpdateGuidance();
            CommandManager.InvalidateRequerySuggested();
            OnPropertyChanged(nameof(CanJog));
        }
    }

    /// <summary>
    /// Banco SQLite em %LOCALAPPDATA%\TracaoGui\tracao.db (v0.7.0). Na primeira vez importa os ensaios do CSV antigo
    /// (Documentos\TracaoGui); uma vez por dia grava uma cópia fechada em Documentos\TracaoGui\backup. Se o banco não
    /// abrir, a GUI continua gravando em CSV, como antes, e avisa.
    /// </summary>
    private static (ResultsViewModel, SqliteResultsStore?) CreateResults()
    {
        var csv = new ResultsCsvStore(ResultsCsvStore.DefaultFolder);
        try
        {
            var db = new SqliteResultsStore(SqliteResultsStore.DefaultPath);
            var imported = db.ImportCsvOnce(csv);
            string? backupNote = null;
            try
            {
                db.BackupDaily(Path.Combine(ResultsCsvStore.DefaultFolder, "backup"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Data.Common.DbException)
            {
                backupNote = " · cópia de segurança falhou: " + ex.Message;
            }

            var note = "Banco: " + db.Location + (imported > 0 ? $" · {imported} ensaios importados do CSV" : "") + backupNote;
            return (new ResultsViewModel(db, note), db);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
                                       System.Data.Common.DbException or DllNotFoundException or TypeInitializationException)
        {
            return (new ResultsViewModel(csv, "Banco indisponível (" + ex.Message + "); gravando em CSV em " + csv.Folder), null);
        }
    }

    private void OnHello(HelloMsg h)
    {
        _hello = h;
        Calibration.RequestInfo(force: true);   // qual calibração vale (vai para cada ensaio no banco)
        _gapMin = h.GapMinMm > 0 ? h.GapMinMm : 40;
        _gapMax = h.GapMaxMm > 0 ? h.GapMaxMm : 250;
        OnPropertyChanged(nameof(GapInputError));
        var cap = h.CapacityG > 0 ? $" · célula {h.CapacityG / 1000.0:0.#} kg" : "";
        FirmwareText = $"{h.Device} {h.Firmware}{cap}";
        if (h.Proto != 1)
        {
            ShowToast($"Protocolo {h.Proto} na Pico; esta tela fala o protocolo 1.", Tone.Warn);
        }
    }

    private void OnSample(SampleMsg s)
    {
        _lastForce = s.ForceN;
        _lastRaw = s.Raw;
        if (IsJogging && _jogLimitN is double lim && s.ForceN is double fj && fj >= lim)
        {
            JogStop();
            ShowToast($"Jog parado: força de {fj:F1} N passou do limite de {lim:F1} N.", Tone.Warn);
        }

        if (_testActive && s.DMm is double d && s.ForceN is double f)
        {
            _curveMm.Add(new CurvePoint(d, f, s.Raw, s.TimeUs));
            var strain = _testGap > 0 ? d / _testGap * 100.0 : d;
            _livePts.Add(new Point(strain, f));
            _liveD = d;
            if (f > _liveFmax)
            {
                _liveFmax = f;
                _liveSeries.Marker = new Point(strain, f);
                _liveSeries.MarkerLabel = "Fmax " + f.ToString("F1", Br) + " N";
            }

            _curveDirty = true;
        }
    }

    private void OnStatus(StatusMsg st)
    {
        if (_st == null)
        {
            // primeiro status depois de conectar: a caixa mostra a abertura que está gravada na Pico (v0.6.1)
            GapInput = st.GapSetMm.ToString(CultureInfo.InvariantCulture);
        }

        _st = st;
        _lastStatusUtc = DateTime.UtcNow;
        if (st.State != State)
        {
            OnState(st.State);
        }

        PhaseText = string.IsNullOrEmpty(st.Phase) ? "—" : st.Phase;
        IsMoving = st.Moving;
        MovingText = st.Moving ? (st.State == 5 ? "Tracionando" : st.Phase == "jog" ? "Jog" : "Em movimento") : "Parado";
        GripsText = st.GripsClosed ? "Fechadas" : "Abertas";
        ReferencedText = st.Referenced ? "Zero válido" : "Sem referência";
        PicoLinkText = st.Link ? "Recebendo a GUI" : "Sem sinal da GUI";
        GapText = st.GapMm is double g ? g.ToString("F2", Br) : "—";
        GapSetText = $"definida {st.GapSetMm} mm";
        GapSetValue = $"{st.GapSetMm} mm";
        if (st.State == 5 && st.TestMs is uint ms)
        {
            // relógio do ensaio pela Pico (vale também se a GUI conectou com o ensaio em andamento)
            _stTestMs = ms;
            _stTestAt = Stopwatch.GetTimestamp();
        }

        Inputs[0].Active = st.Inputs.Reference;
        Inputs[1].Active = st.Inputs.LimitMin;
        Inputs[2].Active = st.Inputs.LimitMax;
        Inputs[3].Active = st.Inputs.EmergencyStop;

        var faults = FaultNames.Describe(st.Faults);
        HasFault = st.State == 8 || st.Faults != 0;
        FaultText = faults.Count > 0 ? string.Join(" · ", faults) : "Falha sem causa informada";

        LoadCellText = "HX711 " + Hx711StatusNames.Name(st.LoadCellStatus);
        LoadCellTone = st.LoadCellStatus == 0 ? Tone.Ok : Tone.Critical;
        CalibratedText = st.Calibrated ? "Calibrada" : "Sem calibração";
        TareText = st.TareN switch
        {
            null => "—",
            double t when Math.Abs(t) < 0.0005 => "Sem tara",
            double t => t.ToString("F2", Br) + " N",
        };
        if (!st.Calibrated)
        {
            LoadCellTone = Tone.Warn;
        }

        if (_lastForce == null && st.ForceN != null)
        {
            _lastForce = st.ForceN;
        }
    }

    private void OnState(int to)
    {
        if (to == State)
        {
            return;
        }

        var from = State;
        State = to;
        StateName = MachineStateNames.Name(to);
        StateTone = to switch
        {
            8 => Tone.Critical,
            5 => Tone.Accent,
            3 or 6 => Tone.Ok,
            1 => Tone.Warn,
            _ => Tone.Neutral,
        };
        CanEditSample = to is not (4 or 5);

        if (to == 5)
        {
            BeginTest();
        }
        else if (from == 5)
        {
            _testActive = false;
            _testClock.Stop();
        }
    }

    private void BeginTest()
    {
        _curveMm.Clear();
        _livePts.Clear();
        _liveSeries.Marker = null;
        _liveSeries.MarkerLabel = null;
        _liveFmax = 0;
        _liveD = 0;
        _finalTestMs = null;
        _stTestMs = null;
        _testGap = _st?.GapSetMm ?? 0;
        _testSample = CurrentSample();
        _testActive = true;
        _testClock.Restart();
        _curveDirty = true;
        ChartCaption = $"Amostra {_testSample?.SampleId ?? "—"} · abertura {_testGap} mm";
        IsResultsTab = false;
    }

    private static readonly string GuiVersion =
        typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "?";

    private void OnResult(ResultMsg r)
    {
        _finalTestMs = r.DurationMs;
        _testClock.Stop();
        var sample = _testSample ?? CurrentSample() ?? new SampleInfo(Operator, SampleId, Material, Direction, 15, null, null);
        var now = DateTime.Now;
        var ts = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, now.Kind);
        var meta = new TestMeta(_hello?.Firmware, GuiVersion, _hello?.CapacityG, _hello?.Sps, _st?.TareN,
            Calibration.CurrentNumber);
        var rec = TestRecord.FromResult(Results.NextNumber, ts, sample, r, _curveMm.ToList(), meta);
        var saved = Results.Add(rec, out var err);
        _testSample = null;

        var fim = r.Ruptured ? "ruptura" : r.End == "curso_maximo" ? "curso máximo, sem ruptura" : r.End;
        if (saved)
        {
            ShowToast($"Ensaio nº {rec.Number} concluído: Fmax {r.FmaxN.ToString("F1", Br)} N ({fim}).",
                r.Ruptured ? Tone.Ok : Tone.Warn, action: true);
        }
        else
        {
            ShowToast($"Ensaio nº {rec.Number} concluído, mas NÃO foi gravado: {err}", Tone.Critical, action: true);
        }

        if (_livePts.Count > 0)
        {
            ChartCaption = $"Amostra {sample.SampleId} · {fim} · Fmax {r.FmaxN.ToString("F1", Br)} N";
        }

        SampleId = SuggestNextId(sample.SampleId) ?? SampleId;
        SavePrefs();
    }

    private void OnAck(AckMsg a)
    {
        Calibration.OnAck(a);
        if (a.Command == "cal")
        {
            return;   // as respostas da calibração aparecem no log da guia Calibração
        }

        if (!a.Ok)
        {
            ShowToast($"Comando \"{CommandLabel(a.Command)}\" recusado: {AckReasons.Describe(a.Why)}.", Tone.Warn);
            if (a.Command == "jog")
            {
                _session?.StopJog();
                IsJogging = false;
            }
        }
        else if (a.Command == "tare")
        {
            ShowToast("Tara feita: a leitura de força voltou a zero. A tara se perde se a Pico for religada.", Tone.Ok);
        }
        else if (a.Command == "gap")
        {
            ShowToast("Abertura de ensaio definida e gravada na Pico (volta ao religar). Vale no próximo \"Ir à abertura\", \"Referenciar\" ou \"Retornar\".",
                Tone.Accent);
        }
    }

    /// <summary>Atualiza números ao vivo, relógio do ensaio, enlace e gráfico (uma vez por quadro).</summary>
    private void RefreshLive()
    {
        if (IsConnected)
        {
            ForceText = _lastForce is double f ? f.ToString("F2", Br) : "—";
            RawText = _lastRaw.ToString("N0", Br);
            var since = DateTime.UtcNow - (_st == null ? _connectedUtc : _lastStatusUtc);
            if (since > TimeSpan.FromSeconds(1.5))
            {
                ConnectionText = _st == null ? "Sem resposta da Pico" : "Pico sem responder";
                ConnectionTone = Tone.Warn;
            }
            else if (_st != null)
            {
                ConnectionText = IsSimulator ? "Simulador" : "Conectado · " + SelectedPort;
                ConnectionTone = Tone.Ok;
            }

            var s = _session;
            if (s != null)
            {
                SamplesText = $"{s.SamplesReceived:N0} amostras · {s.SamplesLost:N0} perdidas";
            }
        }

        long testMs;
        if (State == 5 && _stTestMs is uint stMs)
        {
            testMs = stMs + (long)Stopwatch.GetElapsedTime(_stTestAt).TotalMilliseconds;
        }
        else if (State != 5 && _finalTestMs is uint fin)
        {
            testMs = fin;
        }
        else
        {
            testMs = _testClock.ElapsedMilliseconds;
        }

        TestTimeText = FormatClock(testMs);
        if (_livePts.Count > 0)
        {
            var strain = _livePts[^1].X;
            StrainText = (_testGap > 0 ? strain : 0).ToString("F2", Br);
            DisplacementText = "δ " + _liveD.ToString("F2", Br) + " mm";
            FmaxText = "Fmax " + _liveFmax.ToString("F1", Br) + " N";
        }
        else
        {
            StrainText = "—";
            DisplacementText = "δ —";
            FmaxText = "Fmax —";
        }

        if (_curveDirty)
        {
            _curveDirty = false;
            ChartVersion++;
        }
    }

    /// <summary>Destaca o próximo botão da sequência e explica o que fazer.</summary>
    private void UpdateGuidance()
    {
        string step = "", hint;
        if (!IsConnected)
        {
            hint = "Conecte à Pico (porta COM) ou ao simulador.";
        }
        else if (_st == null)
        {
            hint = "Aguardando o primeiro status da Pico.";
        }
        else
        {
            switch (State)
            {
                case 8:
                    step = "ack";
                    hint = "Falha travada. Corrija a causa (emergência, fim de curso, carga) e clique em Reconhecer.";
                    break;
                case 0:
                    hint = "A Pico está inicializando.";
                    break;
                case 1:
                    step = _st.GripsClosed ? "open" : "ref";
                    hint = _st.GripsClosed
                        ? "Abra as garras antes de referenciar."
                        : "Referencie o carro: ele procura o sensor e define o zero.";
                    break;
                case 2:
                    hint = "Referenciando… aguarde o carro parar.";
                    break;
                case 3 when _st.Moving:
                    hint = _st.Phase == "jog" ? "Jog em andamento." : "Carro em movimento até a abertura de ensaio.";
                    break;
                case 3 when !AtGap:
                    step = "goto";
                    hint = $"Leve o carro até a abertura de ensaio ({_st.GapSetMm} mm).";
                    break;
                case 3 when !SampleValid:
                    hint = "Preencha os dados da amostra (operador, identificação e largura).";
                    break;
                case 3:
                    step = "clamp";
                    hint = "Coloque a amostra entre as garras e feche-as.";
                    break;
                case 4:
                    step = "test";
                    hint = "Amostra fixada. Confira o alinhamento e inicie o ensaio.";
                    break;
                case 5:
                    hint = "Ensaio em andamento. Esc ou Abortar interrompe e retorna o carro.";
                    break;
                case 6:
                    step = "return";
                    hint = "Ensaio concluído. Retire os pedaços e retorne o carro (as garras abrem na chegada).";
                    break;
                case 7:
                    hint = "Retornando à abertura de ensaio…";
                    break;
                default:
                    hint = "";
                    break;
            }
        }

        NextStep = step;
        NextHint = hint;
    }

    // ======================================================================== amostra

    private void ValidateSample()
    {
        string err = "";
        if (string.IsNullOrWhiteSpace(_operator))
        {
            err = "Informe o nome do operador.";
        }
        else if (string.IsNullOrWhiteSpace(_sampleId))
        {
            err = "Informe a identificação da amostra.";
        }
        else if (!TryNum(_widthText, out var w) || w <= 0 || w > 50)
        {
            err = "Largura inválida (mm, até 50). A norma usa 15 mm.";
        }
        else if (!string.IsNullOrWhiteSpace(_grammageText) && (!TryNum(_grammageText, out var g) || g <= 0))
        {
            err = "Gramatura inválida (g/m²) — ou deixe em branco.";
        }
        else if (!string.IsNullOrWhiteSpace(_thicknessText) && (!TryNum(_thicknessText, out var t) || t <= 0))
        {
            err = "Espessura inválida (µm) — ou deixe em branco.";
        }

        SampleError = err;
        SampleValid = err.Length == 0;
        if (IsConnected)
        {
            UpdateGuidance();
        }
    }

    private SampleInfo? CurrentSample()
    {
        if (!SampleValid || !TryNum(_widthText, out var w))
        {
            return null;
        }

        double? g = TryNum(_grammageText, out var gv) ? gv : null;
        double? t = TryNum(_thicknessText, out var tv) ? tv : null;
        return new SampleInfo(_operator.Trim(), _sampleId.Trim(), (_material ?? "").Trim(), _direction, w, g, t);
    }

    /// <summary>"A-07" → "A-08"; "lote3" → "lote4". Null se não termina em número.</summary>
    internal static string? SuggestNextId(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var i = id.Length;
        while (i > 0 && char.IsDigit(id[i - 1]))
        {
            i--;
        }

        if (i == id.Length)
        {
            return null;
        }

        var digits = id[i..];
        if (digits.Length > 15)
        {
            return null;
        }

        var next = (long.Parse(digits, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
        return id[..i] + next.PadLeft(digits.Length, '0');
    }

    public void SavePrefs()
    {
        _prefs.Operator = _operator ?? "";
        _prefs.Material = _material ?? "";
        _prefs.Direction = _direction;
        _prefs.Width = _widthText ?? "";
        _prefs.Grammage = _grammageText ?? "";
        _prefs.Thickness = _thicknessText ?? "";
        _prefs.JogSpeed = _jogSpeed;
        _prefs.Save();
    }

    // ======================================================================== utilitários

    private void ShowToast(string text, Tone tone, bool action = false)
    {
        ToastText = text;
        ToastTone = tone;
        ToastHasAction = action;
        ToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(tone == Tone.Critical || action ? 10 : 6);
        _toastTimer.Start();
    }

    private static string FormatClock(long ms)
    {
        var t = TimeSpan.FromMilliseconds(ms);
        return $"{(int)t.TotalMinutes:00}:{t.Seconds:00},{t.Milliseconds / 100}";
    }

    private static string FaultLabel(FaultEventMsg f)
    {
        var known = FaultNames.Describe(f.Bit);
        return known.Count > 0 ? known[0] : f.Code;
    }

    private static string CommandLabel(string c) => c switch
    {
        "ref" => "Referenciar",
        "goto" => "Ir à abertura",
        "gap" => "Abertura",
        "clamp" => "Fixar",
        "test" => "Iniciar ensaio",
        "abort" => "Abortar",
        "return" => "Retornar",
        "open" => "Abrir garras",
        "ack" => "Reconhecer falha",
        "jog" => "Jog",
        "cal" => "Calibração",
        "tare" => "Tara",
        _ => c,
    };

    private static bool TryNum(string? s, out double v)
    {
        v = 0;
        if (string.IsNullOrWhiteSpace(s))
        {
            return false;
        }

        // aceita vírgula ou ponto decimal
        return double.TryParse(s.Trim().Replace('.', ','), NumberStyles.Float, Br, out v) && !double.IsNaN(v) &&
               !double.IsInfinity(v);
    }

    private static bool TryInt(string? s, out int v) =>
        int.TryParse(s?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Brush FrozenGradient()
    {
        var b = new LinearGradientBrush(Color.FromArgb(0x40, 0x16, 0x37, 0x69), Color.FromArgb(0x05, 0x16, 0x37, 0x69), 90);
        b.Freeze();
        return b;
    }

    public void Dispose()
    {
        _uiTimer.Stop();
        _toastTimer.Stop();
        SavePrefs();
        var s = _session;
        _session = null;
        try
        {
            s?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
        }
    }
}
