using TracaoGui.Core.Protocol;

namespace TracaoGui.Core.Results;

/// <summary>Dados da amostra digitados pelo operador antes do ensaio.</summary>
public sealed record SampleInfo(
    string Operator,
    string SampleId,
    string Material,
    string Direction,
    double WidthMm,
    double? GrammageGm2,
    double? ThicknessUm);

/// <summary>
/// Um ponto da curva: deslocamento desde o início do ensaio (mm) e força filtrada (N). Opcionais (banco SQLite): leitura
/// bruta do HX711 (contagens) e carimbo de tempo da amostra na Pico (us desde o boot).
/// </summary>
public readonly record struct CurvePoint(double DMm, double ForceN, int? Raw = null, ulong? TimeUs = null);

/// <summary>Rastreabilidade do ensaio: versões e configuração da Pico no momento do ensaio.</summary>
public sealed record TestMeta(string? Firmware, string? Gui, int? CellCapacityG, int? Sps, double? TareN,
    uint? CalibrationNumber = null);

/// <summary>Uma calibração gravada na Pico (guia Calibração), para o histórico no banco.</summary>
public sealed record CalibrationRecord(
    uint Number,
    DateTime? PicoTime,
    DateTime RecordedAt,
    string Operator,
    int MassG,
    int ZeroRaw,
    int SpanRaw,
    double CountsPerKgf,
    int CapacityG,
    int Sps,
    string? Firmware);

/// <summary>
/// Um ensaio concluído: dados da amostra, resultado do firmware e grandezas calculadas pela ABNT NBR NM ISO 1924-2.
/// Deslocamento por passos comandados (malha aberta): a deformação e a energia são aproximadas.
/// </summary>
public sealed class TestRecord
{
    public int Number { get; init; }
    public DateTime Timestamp { get; init; }
    public required SampleInfo Sample { get; init; }
    public int GapMm { get; init; }
    public string End { get; init; } = "";
    public double FmaxN { get; init; }
    public double XFmaxMm { get; init; }
    public double XDropMm { get; init; }
    public double TravelMm { get; init; }
    public double DurationS { get; init; }
    public IReadOnlyList<CurvePoint> Curve { get; init; } = Array.Empty<CurvePoint>();
    public TestMeta? Meta { get; init; }

    /// <summary>Chave no banco (null antes de gravar ou se veio do CSV).</summary>
    public long? StoreId { get; set; }

    /// <summary>Marcado pelo operador: ruptura a menos de 10 mm da garra (a norma manda descartar).</summary>
    public bool NearGrip { get; set; }

    public bool Ruptured => End == "ruptura";

    /// <summary>Entra na estatística: rompeu e não foi perto da garra.</summary>
    public bool Valid => Ruptured && !NearGrip;

    /// <summary>Resistência à tração σ = F/b, em kN/m (N/mm).</summary>
    public double TensileKnM => Sample.WidthMm > 0 ? FmaxN / Sample.WidthMm : double.NaN;

    /// <summary>Índice de tração σw = 1000 σ / w, em N·m/g.</summary>
    public double? TensileIndex => Sample.GrammageGm2 is > 0 ? 1000.0 * TensileKnM / Sample.GrammageGm2.Value : null;

    /// <summary>Deformação na ruptura ε = δ / l0 × 100, com δ no início da queda (critério do firmware).</summary>
    public double StrainPct => GapMm > 0 ? XDropMm / GapMm * 100.0 : double.NaN;

    /// <summary>Energia absorvida por área (TEA), em J/m²: trapézios sobre força × deslocamento até o início da queda.</summary>
    public double? TeaJm2 => TensileCalc.Tea(Curve, XDropMm, Sample.WidthMm, GapMm);

    public static TestRecord FromResult(int number, DateTime timestamp, SampleInfo sample, ResultMsg r,
        IReadOnlyList<CurvePoint> curve, TestMeta? meta = null) => new()
    {
        Number = number,
        Timestamp = timestamp,
        Sample = sample,
        GapMm = r.GapMm,
        End = r.End,
        FmaxN = r.FmaxN,
        XFmaxMm = r.XFmaxMm,
        XDropMm = r.XDropMm,
        TravelMm = r.TravelMm,
        DurationS = r.DurationMs / 1000.0,
        Curve = curve,
        Meta = meta,
    };
}

public static class TensileCalc
{
    /// <summary>
    /// TEA (J/m²) = ∫F dδ / (b · l0). Com F em N e δ em mm: N·mm = 1e-3 J; b·l0 em mm² = 1e-6 m².
    /// Integra só até <paramref name="untilMm"/>. Null se não há pontos suficientes.
    /// </summary>
    public static double? Tea(IReadOnlyList<CurvePoint> curve, double untilMm, double widthMm, double gapMm)
    {
        if (curve.Count < 2 || widthMm <= 0 || gapMm <= 0)
        {
            return null;
        }

        double area = 0;
        for (var i = 1; i < curve.Count; i++)
        {
            var a = curve[i - 1];
            var b = curve[i];
            if (a.DMm >= untilMm)
            {
                break;
            }

            var bx = Math.Min(b.DMm, untilMm);
            var dx = bx - a.DMm;
            if (dx <= 0)
            {
                continue;
            }

            area += 0.5 * (Math.Max(0, a.ForceN) + Math.Max(0, b.ForceN)) * dx;
        }

        return area * 1e-3 / (widthMm * gapMm * 1e-6);
    }
}

/// <summary>Média, desvio-padrão amostral (n − 1) e coeficiente de variação de uma série.</summary>
public readonly record struct SeriesStats(int Count, double Mean, double StdDev, double CvPct, double Min, double Max)
{
    public static SeriesStats Of(IEnumerable<double> values)
    {
        var v = values.Where(x => !double.IsNaN(x)).ToList();
        if (v.Count == 0)
        {
            return new SeriesStats(0, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
        }

        var mean = v.Average();
        var sd = v.Count > 1 ? Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / (v.Count - 1)) : double.NaN;
        var cv = mean != 0 && !double.IsNaN(sd) ? sd / Math.Abs(mean) * 100.0 : double.NaN;
        return new SeriesStats(v.Count, mean, sd, cv, v.Min(), v.Max());
    }
}
