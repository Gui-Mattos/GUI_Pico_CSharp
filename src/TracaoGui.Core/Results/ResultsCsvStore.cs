using System.Globalization;
using System.Text;

namespace TracaoGui.Core.Results;

/// <summary>
/// Guarda os ensaios em CSV (separador ';' e vírgula decimal, abre direto no Excel em português).
/// Um arquivo de resultados (ensaios.csv) e uma curva por ensaio (curvas/AAAAMMDD-HHMMSS_amostra.csv).
/// Desde 07/11/2026 o armazenamento principal é o banco SQLite (SqliteResultsStore); este formato continua para a
/// exportação e para importar os ensaios gravados antes do banco.
/// </summary>
public sealed class ResultsCsvStore : IResultsStore
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    private const string Header =
        "numero;data_hora;operador;amostra;material;direcao;largura_mm;gramatura_gm2;espessura_um;abertura_mm;fim;" +
        "fmax_N;resistencia_kNm;indice_Nmg;deformacao_pct;tea_Jm2;x_fmax_mm;x_queda_mm;curso_mm;duracao_s;perto_garra;valido";

    public ResultsCsvStore(string folder)
    {
        Folder = folder;
    }

    public string Folder { get; }
    public string ResultsPath => Path.Combine(Folder, "ensaios.csv");
    public string Location => ResultsPath;
    public string CurvesFolder => Path.Combine(Folder, "curvas");

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TracaoGui");

    public void Append(TestRecord r)
    {
        Directory.CreateDirectory(Folder);
        var newFile = !File.Exists(ResultsPath);
        using (var w = new StreamWriter(ResultsPath, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: newFile)))
        {
            if (newFile)
            {
                w.WriteLine(Header);
            }

            w.WriteLine(Row(r));
        }

        Directory.CreateDirectory(CurvesFolder);
        var curvePath = Path.Combine(CurvesFolder, CurveFileName(r));
        using var c = new StreamWriter(curvePath, append: false, new UTF8Encoding(true));
        c.WriteLine("d_mm;forca_N");
        foreach (var p in r.Curve)
        {
            c.WriteLine(string.Join(';', N(p.DMm, 4), N(p.ForceN, 3)));
        }
    }

    /// <summary>Exporta a lista atual (por exemplo, a sessão) para um arquivo escolhido pelo operador.</summary>
    public static void Export(string path, IEnumerable<TestRecord> records)
    {
        using var w = new StreamWriter(path, append: false, new UTF8Encoding(true));
        w.WriteLine(Header);
        foreach (var r in records)
        {
            w.WriteLine(Row(r));
        }
    }

    /// <summary>
    /// Relê os ensaios gravados a partir de <paramref name="since"/> (por exemplo, hoje), com as curvas, para a lista de
    /// resultados continuar depois de fechar o programa. Linhas ilegíveis são ignoradas. Devolve no máximo
    /// <paramref name="max"/> ensaios, os mais recentes, em ordem cronológica.
    /// </summary>
    public IReadOnlyList<TestRecord> LoadSince(DateTime since, int max = 200)
    {
        if (!File.Exists(ResultsPath))
        {
            return Array.Empty<TestRecord>();
        }

        var lines = File.ReadAllLines(ResultsPath, Encoding.UTF8);
        if (lines.Length < 2)
        {
            return Array.Empty<TestRecord>();
        }

        var cols = SplitCsv(lines[0]);
        int Col(string name) => cols.IndexOf(name);
        var list = new List<TestRecord>();
        for (var i = 1; i < lines.Length; i++)
        {
            var f = SplitCsv(lines[i]);
            string Get(string name) => Col(name) is var k && k >= 0 && k < f.Count ? f[k] : "";
            double? Num(string name) => double.TryParse(Get(name), NumberStyles.Float, Br, out var v) ? v : null;

            if (!DateTime.TryParseExact(Get("data_hora"), "yyyy-MM-dd HH:mm:ss", Br, DateTimeStyles.None, out var ts) ||
                ts < since || !int.TryParse(Get("numero"), NumberStyles.Integer, Br, out var number))
            {
                continue;
            }

            var sample = new SampleInfo(Get("operador"), Get("amostra"), Get("material"), Get("direcao"),
                Num("largura_mm") ?? 15, Num("gramatura_gm2"), Num("espessura_um"));
            list.Add(new TestRecord
            {
                Number = number,
                Timestamp = ts,
                Sample = sample,
                GapMm = (int)(Num("abertura_mm") ?? 0),
                End = Get("fim"),
                FmaxN = Num("fmax_N") ?? 0,
                XFmaxMm = Num("x_fmax_mm") ?? 0,
                XDropMm = Num("x_queda_mm") ?? 0,
                TravelMm = Num("curso_mm") ?? 0,
                DurationS = Num("duracao_s") ?? 0,
                NearGrip = Get("perto_garra") == "sim",
                Curve = LoadCurve(Path.Combine(CurvesFolder, CurveFileName(ts, sample.SampleId))),
            });
        }

        return list.Count > max ? list.GetRange(list.Count - max, max) : list;
    }

    /// <summary>Regrava as colunas perto_garra e valido do ensaio (mesmo número e data/hora) depois que o operador marca.</summary>
    public bool UpdateFlags(TestRecord r)
    {
        if (!File.Exists(ResultsPath))
        {
            return false;
        }

        var lines = File.ReadAllLines(ResultsPath, Encoding.UTF8);
        var key = r.Number.ToString(Br) + ";" + r.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", Br) + ";";
        for (var i = lines.Length - 1; i >= 1; i--)
        {
            if (lines[i].StartsWith(key, StringComparison.Ordinal))
            {
                lines[i] = Row(r);
                File.WriteAllLines(ResultsPath, lines, new UTF8Encoding(true));
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<CurvePoint> LoadCurve(string path)
    {
        if (!File.Exists(path))
        {
            return Array.Empty<CurvePoint>();
        }

        var pts = new List<CurvePoint>();
        foreach (var line in File.ReadLines(path, Encoding.UTF8).Skip(1))
        {
            var p = line.Split(';');
            if (p.Length >= 2 &&
                double.TryParse(p[0], NumberStyles.Float, Br, out var d) &&
                double.TryParse(p[1], NumberStyles.Float, Br, out var fN))
            {
                pts.Add(new CurvePoint(d, fN));
            }
        }

        return pts;
    }

    /// <summary>Separa uma linha com ';' respeitando campos entre aspas (o mesmo escape de <see cref="Esc"/>).</summary>
    internal static List<string> SplitCsv(string line)
    {
        var res = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    sb.Append(ch);
                }
            }
            else if (ch == '"')
            {
                quoted = true;
            }
            else if (ch == ';')
            {
                res.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(ch);
            }
        }

        res.Add(sb.ToString());
        if (res.Count > 0 && res[0].Length > 0 && res[0][0] == '\uFEFF')
        {
            res[0] = res[0][1..];
        }

        return res;
    }

    public static string CurveFileName(TestRecord r) => CurveFileName(r.Timestamp, r.Sample.SampleId);

    private static string CurveFileName(DateTime ts, string sampleId)
    {
        var safe = new string((sampleId.Length > 0 ? sampleId : "amostra")
            .Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        return $"{ts:yyyyMMdd-HHmmss}_{safe}.csv";
    }

    private static string Row(TestRecord r) => string.Join(';',
        r.Number.ToString(Br),
        r.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", Br),
        Esc(r.Sample.Operator),
        Esc(r.Sample.SampleId),
        Esc(r.Sample.Material),
        Esc(r.Sample.Direction),
        N(r.Sample.WidthMm, 2),
        N(r.Sample.GrammageGm2, 1),
        N(r.Sample.ThicknessUm, 1),
        r.GapMm.ToString(Br),
        r.End,
        N(r.FmaxN, 3),
        N(r.TensileKnM, 4),
        N(r.TensileIndex, 2),
        N(r.StrainPct, 3),
        N(r.TeaJm2, 2),
        N(r.XFmaxMm, 4),
        N(r.XDropMm, 4),
        N(r.TravelMm, 4),
        N(r.DurationS, 2),
        r.NearGrip ? "sim" : "nao",
        r.Valid ? "sim" : "nao");

    private static string N(double? v, int dec) =>
        v is double d && !double.IsNaN(d) ? d.ToString("F" + dec, Br) : "";

    private static string Esc(string s) =>
        s.Contains(';') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
