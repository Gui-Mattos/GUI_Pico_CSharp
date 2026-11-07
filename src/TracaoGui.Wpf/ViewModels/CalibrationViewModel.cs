using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using TracaoGui.Core.Protocol;
using TracaoGui.Core.Results;

namespace TracaoGui.Wpf.ViewModels;

/// <summary>
/// Guia Calibração (firmware v0.6.2): comandos do CLI de calibração da célula pela USB, sem o terminal serial.
/// Protegida por senha (bloqueio de operação, não de segurança: quem tiver um terminal serial ainda chega ao CLI).
/// O contador de calibrações e as datas das 3 últimas ficam na flash da Pico (acompanham o aparelho); cada calibração
/// nova também vai para a tabela calibracao do banco.
/// </summary>
public sealed class CalibrationViewModel : ObservableObject
{
    private const string Password = "6587";
    private const int LogMax = 300;
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    private readonly Func<string, long?, bool> _sendCal;
    private readonly Func<bool> _sendInfo;
    private readonly Func<bool> _machineAllowsChanges;
    private readonly Func<string> _operator;
    private readonly Func<string?> _firmware;
    private readonly SqliteResultsStore? _db;
    private DateTime _lastInfoRequest;
    private CalInfoMsg? _info;

    public CalibrationViewModel(Func<string, long?, bool> sendCal, Func<bool> sendInfo, Func<bool> machineAllowsChanges,
        Func<string> operatorName, Func<string?> firmware, SqliteResultsStore? db)
    {
        _sendCal = sendCal;
        _sendInfo = sendInfo;
        _machineAllowsChanges = machineAllowsChanges;
        _operator = operatorName;
        _firmware = firmware;
        _db = db;

        ApplyCapacityCommand = new RelayCommand(() => Cal($"cap {Kg(CapacityInput)}kg"), () => CanChange && Kg(CapacityInput) != null);
        ApplyRateCommand = new RelayCommand(() => Cal($"rate {RateInput}"), () => CanChange);
        SetMassCommand = new RelayCommand(() => Cal($"cal mass {Kg(MassInput)}kg"), () => CanChange && Kg(MassInput) != null);
        ZeroCommand = new RelayCommand(() => Cal("cal zero"), () => CanChange && _info != null);
        SpanCommand = new RelayCommand(() => Cal("cal span"), () => CanChange && _info is { MassSet: true, ZeroDone: true });
        AbortCommand = new RelayCommand(() => Cal("cal abort"), () => IsUnlocked && IsConnected && Capturing);
        SaveCommand = new RelayCommand(Save, () => CanChange);
        TareCommand = new RelayCommand(() => Cal("tare"), () => CanChange);
        ShowCommand = new RelayCommand(() => Cal("show"), () => IsUnlocked && IsConnected);
        EraseCommand = new RelayCommand(Erase, () => CanChange);
        LockCommand = new RelayCommand(Lock, () => IsUnlocked);
        ClearLogCommand = new RelayCommand(() => Log.Clear());
    }

    // ------------------------------------------------------------------------------------------------ senha

    private bool _isUnlocked;
    public bool IsUnlocked
    {
        get => _isUnlocked;
        private set => Set(ref _isUnlocked, value);
    }

    private string _passwordError = "";
    public string PasswordError
    {
        get => _passwordError;
        private set => Set(ref _passwordError, value);
    }

    /// <summary>Chamado pela tela (PasswordBox não tem ligação de dados por segurança do WPF).</summary>
    public void Unlock(string password)
    {
        if (password == Password)
        {
            IsUnlocked = true;
            PasswordError = "";
            AddLog("— guia desbloqueada —");
            RequestInfo(force: true);
        }
        else
        {
            PasswordError = "Senha incorreta.";
        }
    }

    public void Lock()
    {
        IsUnlocked = false;
        PasswordError = "";
    }

    // ------------------------------------------------------------------------------------------------ conexão e estado

    private bool _isConnected;
    public bool IsConnected
    {
        get => _isConnected;
        set
        {
            if (Set(ref _isConnected, value) && !value)
            {
                _info = null;
                ApplyInfo(null);
            }
        }
    }

    private bool CanChange => IsUnlocked && IsConnected && !Capturing && _machineAllowsChanges();

    private bool Capturing => _info?.Busy != null;

    /// <summary>Chamado a cada quadro (~30 Hz) pela tela principal: pede o estado a 2 Hz enquanto a guia está aberta.</summary>
    public void Tick(bool visible)
    {
        if (visible && IsUnlocked)
        {
            RequestInfo(force: false);
        }
    }

    /// <summary>Pede o estado da calibração (também ao conectar, para saber qual calibração vale nos ensaios).</summary>
    public void RequestInfo(bool force)
    {
        if (!IsConnected || (!force && DateTime.UtcNow - _lastInfoRequest < TimeSpan.FromMilliseconds(Capturing ? 250 : 500)))
        {
            return;
        }

        _lastInfoRequest = DateTime.UtcNow;
        _sendInfo();
    }

    /// <summary>Número da calibração que vale agora (null se ainda não se sabe). Vai para cada ensaio no banco.</summary>
    public uint? CurrentNumber => _info?.Count;

    public void OnInfo(CalInfoMsg m)
    {
        var previous = _info;
        _info = m;
        ApplyInfo(m);
        if (previous != null && m.Count > previous.Count && m.Valid)
        {
            RecordInHistory(m);
        }

        CommandManagerRequery();
    }

    /// <summary>Linha de texto da Pico: entra no log, menos a telemetria de texto que se repete sozinha.</summary>
    public void OnText(string line)
    {
        if (!IsUnlocked || IsNoise(line))
        {
            return;
        }

        AddLog(line);
    }

    internal static bool IsNoise(string line) =>
        string.IsNullOrWhiteSpace(line) || line.StartsWith("t=", StringComparison.Ordinal) ||
        line.StartsWith("tracao-fw", StringComparison.Ordinal) || line.StartsWith("RP2350 revisao", StringComparison.Ordinal);

    public void OnAck(AckMsg a)
    {
        if (a.Command == "cal" && !a.Ok)
        {
            AddLog("recusado: " + AckReasons.Describe(a.Why));
        }
    }

    public ObservableCollection<string> Log { get; } = new();

    private void AddLog(string line)
    {
        Log.Add($"{DateTime.Now:HH:mm:ss}  {line}");
        while (Log.Count > LogMax)
        {
            Log.RemoveAt(0);
        }
    }

    // ------------------------------------------------------------------------------------------------ entradas

    private string _capacityInput = "36";
    public string CapacityInput
    {
        get => _capacityInput;
        set => Set(ref _capacityInput, value);
    }

    public int[] Rates { get; } = { 80, 40, 20, 10 };

    private int _rateInput = 80;
    public int RateInput
    {
        get => _rateInput;
        set => Set(ref _rateInput, value);
    }

    private string _massInput = "";
    public string MassInput
    {
        get => _massInput;
        set => Set(ref _massInput, value);
    }

    // ------------------------------------------------------------------------------------------------ jog

    /// <summary>Velocidades lentas: a corrente com a célula de referência é muito rígida (pouco curso, muita força).</summary>
    public double[] JogSpeeds { get; } = { 1, 2, 5, 10, 20, 50 };

    private double _jogSpeed = 2;
    public double JogSpeed
    {
        get => _jogSpeed;
        set => Set(ref _jogSpeed, value);
    }

    private string _jogLimitInput = "25";
    /// <summary>Limite do jog afastando, em kgf. A sobrecarga da Pico é 5/6 da capacidade (30 kgf para 36 kg).</summary>
    public string JogLimitInput
    {
        get => _jogLimitInput;
        set
        {
            if (Set(ref _jogLimitInput, value))
            {
                OnPropertyChanged(nameof(JogLimitText));
            }
        }
    }

    /// <summary>Limite em N, ou null se o texto for inválido (o jog afastando fica bloqueado pela tela).</summary>
    public double? JogLimitN => Kg(JogLimitInput) is string kg ? double.Parse(kg, CultureInfo.InvariantCulture) * 9.80665 : null;

    public string JogLimitText => JogLimitN is double n ? $"para sozinho em {n:F0} N" : "limite inválido: afastar fica bloqueado";

    /// <summary>Texto em kg (vírgula ou ponto) → "20" ou "2.5" para o firmware; null se inválido.</summary>
    private static string? Kg(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) ||
            !double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var kg) ||
            kg <= 0 || kg > 200)
        {
            return null;
        }

        return kg.ToString("0.###", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------------------------------------ comandos

    public RelayCommand ApplyCapacityCommand { get; }
    public RelayCommand ApplyRateCommand { get; }
    public RelayCommand SetMassCommand { get; }
    public RelayCommand ZeroCommand { get; }
    public RelayCommand SpanCommand { get; }
    public RelayCommand AbortCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand TareCommand { get; }
    public RelayCommand ShowCommand { get; }
    public RelayCommand EraseCommand { get; }
    public RelayCommand LockCommand { get; }
    public RelayCommand ClearLogCommand { get; }

    private void Cal(string line, long? ts = null)
    {
        AddLog("> " + line);
        if (!_sendCal(line, ts))
        {
            AddLog("não enviado: a porta não está aberta");
        }
    }

    private void Save()
    {
        // a Pico não tem relógio: a data e a hora vão junto com o comando
        Cal("cal save", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    private void Erase()
    {
        var ok = MessageBox.Show(
            "Apagar a calibração e a configuração gravadas na Pico?\n\nA célula fica SEM calibração, o contador de " +
            "calibrações volta a zero e a abertura de ensaio gravada se perde. O histórico no banco do PC continua.",
            "Apagar calibração", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (ok == MessageBoxResult.OK)
        {
            Cal("cal erase");
        }
    }

    private static void CommandManagerRequery() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();

    private void RecordInHistory(CalInfoMsg m)
    {
        if (_db == null)
        {
            return;
        }

        try
        {
            _db.AddCalibration(new CalibrationRecord(m.Count, m.When(0), DateTime.Now, _operator(), m.MassG, m.ZeroRaw,
                m.SpanRaw, m.CountsPerKgf, m.CapacityG, m.Sps, _firmware()));
            AddLog($"— calibração nº {m.Count} registrada no banco do PC —");
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or System.IO.IOException or UnauthorizedAccessException)
        {
            AddLog("não foi possível registrar no banco: " + ex.Message);
        }
    }

    // ------------------------------------------------------------------------------------------------ textos da tela

    private void ApplyInfo(CalInfoMsg? m)
    {
        if (m == null)
        {
            CapacityText = RateText = MassText = ZeroText = SpanText = CpkText = TareText = "—";
            CalibratedText = "—";
            CalibratedTone = Tone.Neutral;
            CountText = "—";
            Last1 = Last2 = Last3 = "—";
            UnsavedVisible = false;
            CaptureText = "";
            CaptureProgress = 0;
            StepHint = IsConnected ? "Aguardando a Pico…" : "Conecte à Pico (ou ao simulador) para calibrar.";
            return;
        }

        CapacityText = $"{m.CapacityG / 1000.0:0.###} kg ({m.CapacityG / 1000.0 * 9.80665:0.#} N)";
        RateText = $"{m.Sps} SPS";
        CalibratedText = m.Valid ? (m.Unsaved ? "Calibrada (não gravada)" : "Calibrada") : "Sem calibração";
        CalibratedTone = !m.Valid ? Tone.Critical : m.Unsaved ? Tone.Warn : Tone.Ok;
        MassText = m.Valid ? $"{m.MassG / 1000.0:0.###} kg" : "—";
        ZeroText = m.Valid ? m.ZeroRaw.ToString("N0", Br) : "—";
        SpanText = m.Valid ? m.SpanRaw.ToString("N0", Br) : "—";
        CpkText = m.Valid ? m.CountsPerKgf.ToString("N1", Br) : "—";
        TareText = Math.Abs(m.TareN) < 0.0005 ? "sem tara" : m.TareN.ToString("F3", Br) + " N";
        CountText = m.Count.ToString(Br);
        Last1 = Slot(m, 0);
        Last2 = Slot(m, 1);
        Last3 = Slot(m, 2);
        UnsavedVisible = m.Unsaved;
        if (m.Busy != null)
        {
            CaptureText = (m.Busy == "zero" ? "Capturando o zero" : "Capturando a massa") + $"… {m.Progress}/{m.Of} amostras";
            CaptureProgress = m.Of > 0 ? 100.0 * m.Progress / m.Of : 0;
        }
        else
        {
            CaptureText = "";
            CaptureProgress = 0;
        }

        StepHint = m.Busy != null ? "Não toque no aparelho até terminar a captura."
            : m.Unsaved ? "Confira a leitura com a referência e clique em \"Gravar na Pico\"."
            : !m.ZeroDone ? "1) Sem carga na célula (corrente frouxa), clique em \"Capturar zero\"."
            : !m.MassSet ? "2) Aplique a carga com o jog. 3) Leia o indicador e digite o valor em \"Valor de referência\"."
            : $"4) Confira se o indicador ainda mostra {m.MassSelectedG / 1000.0:0.###} kgf e clique em \"Capturar carga\".";
        MassSelectedText = m.MassSet ? $"definido: {m.MassSelectedG / 1000.0:0.###} kgf" : "não definido";
        ZeroDoneText = m.ZeroDone ? "zero capturado" : "";
    }

    private static string Slot(CalInfoMsg m, int i)
    {
        if (m.Count <= i)
        {
            return "—";
        }

        var n = m.Count - (uint)i;
        return m.When(i) is DateTime w ? $"nº {n} · {w.ToString("dd/MM/yyyy HH:mm", Br)}" : $"nº {n} · sem data (gravada pelo terminal)";
    }

    private string _capacityText = "—";
    public string CapacityText { get => _capacityText; private set => Set(ref _capacityText, value); }

    private string _rateText = "—";
    public string RateText { get => _rateText; private set => Set(ref _rateText, value); }

    private string _calibratedText = "—";
    public string CalibratedText { get => _calibratedText; private set => Set(ref _calibratedText, value); }

    private Tone _calibratedTone = Tone.Neutral;
    public Tone CalibratedTone { get => _calibratedTone; private set => Set(ref _calibratedTone, value); }

    private string _massText = "—";
    public string MassText { get => _massText; private set => Set(ref _massText, value); }

    private string _zeroText = "—";
    public string ZeroText { get => _zeroText; private set => Set(ref _zeroText, value); }

    private string _spanText = "—";
    public string SpanText { get => _spanText; private set => Set(ref _spanText, value); }

    private string _cpkText = "—";
    public string CpkText { get => _cpkText; private set => Set(ref _cpkText, value); }

    private string _tareText = "—";
    public string TareText { get => _tareText; private set => Set(ref _tareText, value); }

    private string _countText = "—";
    public string CountText { get => _countText; private set => Set(ref _countText, value); }

    private string _last1 = "—";
    public string Last1 { get => _last1; private set => Set(ref _last1, value); }

    private string _last2 = "—";
    public string Last2 { get => _last2; private set => Set(ref _last2, value); }

    private string _last3 = "—";
    public string Last3 { get => _last3; private set => Set(ref _last3, value); }

    private bool _unsavedVisible;
    public bool UnsavedVisible { get => _unsavedVisible; private set => Set(ref _unsavedVisible, value); }

    private string _captureText = "";
    public string CaptureText { get => _captureText; private set => Set(ref _captureText, value); }

    private double _captureProgress;
    public double CaptureProgress { get => _captureProgress; private set => Set(ref _captureProgress, value); }

    private string _stepHint = "Conecte à Pico (ou ao simulador) para calibrar.";
    public string StepHint { get => _stepHint; private set => Set(ref _stepHint, value); }

    private string _massSelectedText = "não definida";
    public string MassSelectedText { get => _massSelectedText; private set => Set(ref _massSelectedText, value); }

    private string _zeroDoneText = "";
    public string ZeroDoneText { get => _zeroDoneText; private set => Set(ref _zeroDoneText, value); }
}
