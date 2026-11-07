using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using TracaoGui.Core.Results;
using TracaoGui.Wpf.Controls;

namespace TracaoGui.Wpf.ViewModels;

/// <summary>Uma linha da tabela de resultados.</summary>
public sealed class ResultRow : ObservableObject
{
    public ResultRow(TestRecord record)
    {
        Record = record;
    }

    public event Action<ResultRow>? FlagsChanged;

    public TestRecord Record { get; }
    public int Number => Record.Number;
    public string Time => Record.Timestamp.ToString("dd/MM HH:mm", CultureInfo.CurrentCulture);
    public string SampleId => Record.Sample.SampleId;
    public string Operator => Record.Sample.Operator;
    public string Direction => Record.Sample.Direction;
    public double FmaxN => Record.FmaxN;
    public double TensileKnM => Record.TensileKnM;
    public double? TensileIndex => Record.TensileIndex;
    public double StrainPct => Record.StrainPct;
    public double? TeaJm2 => Record.TeaJm2;
    public string EndText => Record.Ruptured ? "Ruptura" : Record.End == "curso_maximo" ? "Curso máx." : Record.End;
    public Tone EndTone => Record.Ruptured ? Tone.Ok : Tone.Warn;
    public bool Valid => Record.Valid;
    public string ValidText => Record.Valid ? "Sim" : "Não";
    public Tone ValidTone => Record.Valid ? Tone.Ok : Tone.Neutral;

    /// <summary>Ruptura a menos de 10 mm da garra: a norma manda descartar. Marcado pelo operador depois do ensaio.</summary>
    public bool NearGrip
    {
        get => Record.NearGrip;
        set
        {
            if (Record.NearGrip == value)
            {
                return;
            }

            Record.NearGrip = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Valid));
            OnPropertyChanged(nameof(ValidText));
            OnPropertyChanged(nameof(ValidTone));
            FlagsChanged?.Invoke(this);
        }
    }

    /// <summary>Curva em deformação (%) × força (N), para o gráfico.</summary>
    public IReadOnlyList<Point> StrainCurve => _strainCurve ??= Record.GapMm > 0
        ? Record.Curve.Select(p => new Point(p.DMm / Record.GapMm * 100.0, p.ForceN)).ToList()
        : new List<Point>();

    private List<Point>? _strainCurve;
}

/// <summary>Uma grandeza da estatística da série.</summary>
public sealed record StatRow(string Label, string Value, string Unit, string Detail);

/// <summary>
/// Guia Resultados: lista dos últimos ensaios (os de hoje são relidos do CSV ao abrir), estatística da série
/// (média, desvio-padrão, CV, mínimo e máximo dos válidos) e as curvas sobrepostas.
/// </summary>
public sealed class ResultsViewModel : ObservableObject
{
    private static readonly Brush OverlayBrush = Frozen(Color.FromArgb(0x55, 0x16, 0x37, 0x69));
    private static readonly Brush HighlightBrush = Frozen(Color.FromRgb(0x16, 0x37, 0x69));

    private readonly IResultsStore _store;
    private ResultRow? _selected;
    private int _chartVersion;
    private string _countText = "Nenhum ensaio";
    private string _cvText = "—";
    private Tone _cvTone = Tone.Neutral;
    private string _cvNote = "Mínimo de 2 ensaios válidos.";
    private string _storageText = "";

    public ResultsViewModel(IResultsStore store, string? storageNote = null)
    {
        _store = store;
        ExportCommand = new RelayCommand(Export, () => Rows.Count > 0);
        NewSeriesCommand = new RelayCommand(NewSeries, () => Rows.Count > 0);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        StorageText = storageNote ?? "Gravando em " + store.Location;
    }

    /// <summary>Mais recente primeiro.</summary>
    public ObservableCollection<ResultRow> Rows { get; } = new();

    public ObservableCollection<StatRow> Stats { get; } = new();

    public List<ChartSeries> Curves { get; } = new();

    public RelayCommand ExportCommand { get; }
    public RelayCommand NewSeriesCommand { get; }
    public RelayCommand OpenFolderCommand { get; }

    public int NextNumber => Rows.Count == 0 ? 1 : Rows.Max(r => r.Number) + 1;

    public ResultRow? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                RebuildChart();
            }
        }
    }

    public int ChartVersion
    {
        get => _chartVersion;
        private set => Set(ref _chartVersion, value);
    }

    public string CountText
    {
        get => _countText;
        private set => Set(ref _countText, value);
    }

    public string CvText
    {
        get => _cvText;
        private set => Set(ref _cvText, value);
    }

    public Tone CvTone
    {
        get => _cvTone;
        private set => Set(ref _cvTone, value);
    }

    public string CvNote
    {
        get => _cvNote;
        private set => Set(ref _cvNote, value);
    }

    public string StorageText
    {
        get => _storageText;
        private set => Set(ref _storageText, value);
    }

    public bool HasRows => Rows.Count > 0;

    /// <summary>Relê os ensaios de hoje (a série continua depois de reabrir o programa).</summary>
    public void LoadToday()
    {
        try
        {
            foreach (var r in _store.LoadSince(DateTime.Today))
            {
                Insert(new ResultRow(r));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Data.Common.DbException)
        {
            StorageText = "Não foi possível ler " + _store.Location + ": " + ex.Message;
        }

        Selected = Rows.FirstOrDefault();
        Refresh();
    }

    /// <summary>Acrescenta um ensaio recém-concluído e grava no banco. Devolve false se a gravação falhou.</summary>
    public bool Add(TestRecord record, out string? error)
    {
        var row = new ResultRow(record);
        Insert(row);
        Selected = row;
        Refresh();
        try
        {
            _store.Append(record);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Data.Common.DbException)
        {
            error = ex.Message;
            StorageText = "Falha ao gravar em " + _store.Location + ": " + ex.Message;
            return false;
        }
    }

    private void Insert(ResultRow row)
    {
        row.FlagsChanged += OnFlagsChanged;
        Rows.Insert(0, row);
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(NextNumber));
    }

    private void OnFlagsChanged(ResultRow row)
    {
        try
        {
            _store.UpdateFlags(row.Record);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Data.Common.DbException)
        {
            StorageText = "Falha ao atualizar a marcação no banco: " + ex.Message;
        }

        Refresh();
    }

    private void Refresh()
    {
        var all = Rows.Select(r => r.Record).ToList();
        var valid = all.Where(r => r.Valid).ToList();
        CountText = all.Count == 0
            ? "Nenhum ensaio"
            : $"{valid.Count} válido{(valid.Count == 1 ? "" : "s")} de {all.Count} ensaio{(all.Count == 1 ? "" : "s")}";

        var fmax = SeriesStats.Of(valid.Select(r => r.FmaxN));
        if (fmax.Count >= 2 && !double.IsNaN(fmax.CvPct))
        {
            CvText = fmax.CvPct.ToString("F1", CultureInfo.CurrentCulture) + " %";
            CvTone = fmax.CvPct <= 3.8 ? Tone.Ok : Tone.Warn;
            CvNote = fmax.CvPct <= 3.8
                ? "Dentro da meta de repetibilidade (CV ≤ 3,8 %)."
                : "Acima da meta (CV ≤ 3,8 %): confira amostras e fixação.";
        }
        else
        {
            CvText = "—";
            CvTone = Tone.Neutral;
            CvNote = "Mínimo de 2 ensaios válidos.";
        }

        Stats.Clear();
        Stats.Add(Row("Força máxima", fmax, "N", 2));
        Stats.Add(Row("Resistência à tração", SeriesStats.Of(valid.Select(r => r.TensileKnM)), "kN/m", 3));
        Stats.Add(Row("Índice de tração", SeriesStats.Of(valid.Where(r => r.TensileIndex.HasValue).Select(r => r.TensileIndex!.Value)), "N·m/g", 1));
        Stats.Add(Row("Deformação na ruptura", SeriesStats.Of(valid.Select(r => r.StrainPct)), "%", 2));
        Stats.Add(Row("Energia absorvida (TEA)", SeriesStats.Of(valid.Where(r => r.TeaJm2.HasValue).Select(r => r.TeaJm2!.Value)), "J/m²", 1));
        RebuildChart();
    }

    private static StatRow Row(string label, SeriesStats s, string unit, int dec)
    {
        string F(double v) => double.IsNaN(v) ? "—" : v.ToString("F" + dec, CultureInfo.CurrentCulture);
        if (s.Count == 0)
        {
            return new StatRow(label, "—", unit, "sem ensaios válidos");
        }

        var value = s.Count >= 2 ? $"{F(s.Mean)} ± {F(s.StdDev)}" : F(s.Mean);
        var detail = s.Count >= 2 ? $"mín. {F(s.Min)} · máx. {F(s.Max)} · n = {s.Count}" : "n = 1";
        return new StatRow(label, value, unit, detail);
    }

    private void RebuildChart()
    {
        Curves.Clear();
        foreach (var r in Rows.Reverse())
        {
            if (r == _selected)
            {
                continue;
            }

            Curves.Add(new ChartSeries(r.StrainCurve, OverlayBrush, 1.3));
        }

        if (_selected is { } sel && sel.StrainCurve.Count > 0)
        {
            var peak = sel.StrainCurve.MaxBy(p => p.Y);
            Curves.Add(new ChartSeries(sel.StrainCurve, HighlightBrush, 2.4)
            {
                Marker = peak,
                MarkerLabel = $"Nº {sel.Number} · {sel.FmaxN.ToString("F1", CultureInfo.CurrentCulture)} N",
            });
        }

        ChartVersion++;
    }

    private void Export()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Exportar resultados",
            Filter = "CSV (separado por ponto e vírgula)|*.csv",
            FileName = $"ensaios_{DateTime.Now:yyyyMMdd-HHmm}.csv",
        };
        if (dlg.ShowDialog() != true)
        {
            return;
        }

        try
        {
            ResultsCsvStore.Export(dlg.FileName, Rows.Reverse().Select(r => r.Record));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Data.Common.DbException)
        {
            MessageBox.Show("Não foi possível exportar: " + ex.Message, "Exportar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void NewSeries()
    {
        var ok = MessageBox.Show(
            "Começar uma nova série? A lista e a estatística são zeradas na tela; os ensaios gravados continuam no banco.",
            "Nova série", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (ok != MessageBoxResult.OK)
        {
            return;
        }

        foreach (var r in Rows)
        {
            r.FlagsChanged -= OnFlagsChanged;
        }

        Rows.Clear();
        Selected = null;
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(NextNumber));
        Refresh();
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_store.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + _store.Folder + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            MessageBox.Show("Não foi possível abrir a pasta: " + ex.Message, "Resultados", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
