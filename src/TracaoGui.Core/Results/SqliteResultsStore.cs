using System.Data;
using System.Data.Common;
using System.Globalization;

namespace TracaoGui.Core.Results;

/// <summary>
/// Banco SQLite dos ensaios (semana S3 do cronograma). Um arquivo, sem servidor.
/// Tabelas (esquema 2, PRAGMA user_version; o 1 é migrado sozinho):
///   ensaio  uma linha por ensaio: amostra, resultado do firmware, marcação "perto da garra" e rastreabilidade
///           (firmware, GUI, capacidade da célula, taxa, tara no início do ensaio);
///   curva   os pontos do ensaio (deslocamento, força filtrada, leitura bruta do HX711, carimbo de tempo da Pico);
///   calibracao  histórico das calibrações gravadas na Pico pela guia Calibração (esquema 2);
///   meta    chave/valor (importação do CSV antigo, cópia de segurança).
/// ensaio.calibracao_n (esquema 2): número da calibração da Pico que valia no ensaio.
/// Visão v_ensaio: grandezas da ABNT NBR NM ISO 1924-2 que saem direto do SQL (para relatórios na intranet).
/// Escrito em ADO.NET genérico (DbConnection): no Windows usa Microsoft.Data.Sqlite (SqliteConnections.cs).
/// </summary>
public sealed class SqliteResultsStore : IResultsStore
{
    public const int SchemaVersion = 2;
    private const string TsFormat = "yyyy-MM-dd HH:mm:ss.fff";

    private readonly Func<string, DbConnection> _connect;

    public SqliteResultsStore(string dbPath, Func<string, DbConnection>? connect = null)
    {
        DbPath = dbPath;
        _connect = connect ?? SqliteConnections.Open;
        var dir = Path.GetDirectoryName(Path.GetFullPath(dbPath));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var c = Open();
        Migrate(c);
    }

    public string DbPath { get; }
    public string Folder => Path.GetDirectoryName(Path.GetFullPath(DbPath)) ?? ".";
    public string Location => DbPath;

    /// <summary>
    /// %LOCALAPPDATA%\TracaoGui\tracao.db: fora do OneDrive (sincronizar um SQLite aberto pode corrompê-lo).
    /// A cópia de segurança diária vai para Documentos (ver <see cref="BackupDaily"/>).
    /// </summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TracaoGui", "tracao.db");

    // ------------------------------------------------------------------------------------------------ esquema

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS ensaio (
            id            INTEGER PRIMARY KEY,
            numero        INTEGER NOT NULL,
            data_hora     TEXT    NOT NULL,      -- hora local, yyyy-MM-dd HH:mm:ss.fff
            operador      TEXT    NOT NULL DEFAULT '',
            amostra       TEXT    NOT NULL,
            material      TEXT    NOT NULL DEFAULT '',
            direcao       TEXT    NOT NULL DEFAULT '',   -- MD / CD
            largura_mm    REAL    NOT NULL,
            gramatura_gm2 REAL,
            espessura_um  REAL,
            abertura_mm   INTEGER NOT NULL,
            fim           TEXT    NOT NULL,      -- ruptura | curso_maximo
            fmax_n        REAL    NOT NULL,
            x_fmax_mm     REAL    NOT NULL,
            x_queda_mm    REAL    NOT NULL,
            curso_mm      REAL    NOT NULL,
            duracao_s     REAL    NOT NULL,
            perto_garra   INTEGER NOT NULL DEFAULT 0 CHECK (perto_garra IN (0, 1)),
            tara_n        REAL,                  -- tara ativa na Pico durante o ensaio
            firmware      TEXT,
            gui           TEXT,
            celula_cap_g  INTEGER,
            taxa_sps      INTEGER,
            origem        TEXT    NOT NULL DEFAULT 'gui'   -- gui | csv (importado)
        );
        CREATE INDEX IF NOT EXISTS ix_ensaio_data ON ensaio (data_hora);
        CREATE INDEX IF NOT EXISTS ix_ensaio_amostra ON ensaio (amostra);

        CREATE TABLE IF NOT EXISTS curva (
            ensaio_id INTEGER NOT NULL REFERENCES ensaio (id) ON DELETE CASCADE,
            i         INTEGER NOT NULL,
            d_mm      REAL    NOT NULL,
            f_n       REAL    NOT NULL,
            bruto     INTEGER,
            t_us      INTEGER,
            PRIMARY KEY (ensaio_id, i)
        ) WITHOUT ROWID;

        CREATE TABLE IF NOT EXISTS meta (
            chave TEXT PRIMARY KEY,
            valor TEXT NOT NULL
        );

        CREATE VIEW IF NOT EXISTS v_ensaio AS
        SELECT e.*,
               CASE WHEN largura_mm > 0 THEN fmax_n / largura_mm END                         AS resistencia_knm,
               CASE WHEN largura_mm > 0 AND gramatura_gm2 > 0
                    THEN 1000.0 * fmax_n / largura_mm / gramatura_gm2 END                     AS indice_nmg,
               CASE WHEN abertura_mm > 0 THEN 100.0 * x_queda_mm / abertura_mm END            AS deformacao_pct,
               CASE WHEN fim = 'ruptura' AND perto_garra = 0 THEN 1 ELSE 0 END                AS valido
        FROM ensaio e;
        """;

    private const string SchemaV2 = """
        ALTER TABLE ensaio ADD COLUMN calibracao_n INTEGER;
        CREATE TABLE IF NOT EXISTS calibracao (
            id             INTEGER PRIMARY KEY,
            numero         INTEGER NOT NULL,      -- contador da Pico (1, 2, ...)
            data_hora_pico TEXT,                  -- data enviada pela GUI e gravada na flash (hora local)
            registrado_em  TEXT    NOT NULL,      -- quando a GUI viu a calibração nova
            operador       TEXT    NOT NULL DEFAULT '',
            massa_g        INTEGER NOT NULL,
            zero           INTEGER NOT NULL,
            span           INTEGER NOT NULL,
            contagens_kgf  REAL    NOT NULL,
            capacidade_g   INTEGER NOT NULL,
            taxa_sps       INTEGER NOT NULL,
            firmware       TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_calibracao_numero ON calibracao (numero);
        """;

    private static void Migrate(DbConnection c)
    {
        var version = Convert.ToInt32(Scalar(c, "PRAGMA user_version;"), CultureInfo.InvariantCulture);
        if (version > SchemaVersion)
        {
            throw new InvalidDataException(
                $"O banco é do esquema {version}, mais novo que este programa ({SchemaVersion}). Atualize a GUI.");
        }

        if (version < 1)
        {
            using var tx = c.BeginTransaction();
            Exec(c, Schema, tx);
            Exec(c, "PRAGMA user_version = 1;", tx);
            tx.Commit();
            version = 1;
        }

        if (version < 2)
        {
            using var tx = c.BeginTransaction();
            Exec(c, SchemaV2, tx);
            Exec(c, "PRAGMA user_version = 2;", tx);
            tx.Commit();
        }
    }

    // ------------------------------------------------------------------------------------------------ gravação

    public void Append(TestRecord r) => Insert(r, "gui");

    private void Insert(TestRecord r, string origin)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        using (var cmd = Cmd(c, tx, """
            INSERT INTO ensaio (numero, data_hora, operador, amostra, material, direcao, largura_mm, gramatura_gm2,
                                espessura_um, abertura_mm, fim, fmax_n, x_fmax_mm, x_queda_mm, curso_mm, duracao_s,
                                perto_garra, tara_n, firmware, gui, celula_cap_g, taxa_sps, origem, calibracao_n)
            VALUES (@numero, @data_hora, @operador, @amostra, @material, @direcao, @largura, @gramatura, @espessura,
                    @abertura, @fim, @fmax, @x_fmax, @x_queda, @curso, @duracao, @perto, @tara, @firmware, @gui,
                    @cap, @sps, @origem, @cal_n);
            """))
        {
            var s = r.Sample;
            var m = r.Meta;
            Add(cmd, "@numero", r.Number);
            Add(cmd, "@data_hora", r.Timestamp.ToString(TsFormat, CultureInfo.InvariantCulture));
            Add(cmd, "@operador", s.Operator ?? "");
            Add(cmd, "@amostra", s.SampleId ?? "");
            Add(cmd, "@material", s.Material ?? "");
            Add(cmd, "@direcao", s.Direction ?? "");
            Add(cmd, "@largura", s.WidthMm);
            Add(cmd, "@gramatura", s.GrammageGm2);
            Add(cmd, "@espessura", s.ThicknessUm);
            Add(cmd, "@abertura", r.GapMm);
            Add(cmd, "@fim", r.End);
            Add(cmd, "@fmax", r.FmaxN);
            Add(cmd, "@x_fmax", r.XFmaxMm);
            Add(cmd, "@x_queda", r.XDropMm);
            Add(cmd, "@curso", r.TravelMm);
            Add(cmd, "@duracao", r.DurationS);
            Add(cmd, "@perto", r.NearGrip ? 1 : 0);
            Add(cmd, "@tara", m?.TareN);
            Add(cmd, "@firmware", m?.Firmware);
            Add(cmd, "@gui", m?.Gui);
            Add(cmd, "@cap", m?.CellCapacityG);
            Add(cmd, "@sps", m?.Sps);
            Add(cmd, "@origem", origin);
            Add(cmd, "@cal_n", m?.CalibrationNumber is uint cn ? (long?)cn : null);
            cmd.ExecuteNonQuery();
        }

        var id = Convert.ToInt64(Scalar(c, "SELECT last_insert_rowid();", tx), CultureInfo.InvariantCulture);
        using (var cmd = Cmd(c, tx, "INSERT INTO curva (ensaio_id, i, d_mm, f_n, bruto, t_us) VALUES (@id, @i, @d, @f, @raw, @t);"))
        {
            var pId = Add(cmd, "@id", id);
            var pI = Add(cmd, "@i", 0);
            var pD = Add(cmd, "@d", 0.0);
            var pF = Add(cmd, "@f", 0.0);
            var pRaw = Add(cmd, "@raw", null);
            var pT = Add(cmd, "@t", null);
            cmd.Prepare();
            for (var i = 0; i < r.Curve.Count; i++)
            {
                var p = r.Curve[i];
                pI.Value = i;
                pD.Value = p.DMm;
                pF.Value = p.ForceN;
                pRaw.Value = p.Raw is int raw ? raw : DBNull.Value;
                pT.Value = p.TimeUs is ulong t ? (long)t : DBNull.Value;
                cmd.ExecuteNonQuery();
            }
        }

        tx.Commit();
        r.StoreId = id;
    }

    public bool UpdateFlags(TestRecord r)
    {
        using var c = Open();
        using var cmd = r.StoreId is long id
            ? Cmd(c, null, "UPDATE ensaio SET perto_garra = @perto WHERE id = @id;")
            : Cmd(c, null, "UPDATE ensaio SET perto_garra = @perto WHERE numero = @numero AND data_hora = @data_hora;");
        Add(cmd, "@perto", r.NearGrip ? 1 : 0);
        if (r.StoreId is long id2)
        {
            Add(cmd, "@id", id2);
        }
        else
        {
            Add(cmd, "@numero", r.Number);
            Add(cmd, "@data_hora", r.Timestamp.ToString(TsFormat, CultureInfo.InvariantCulture));
        }

        return cmd.ExecuteNonQuery() > 0;
    }

    // ------------------------------------------------------------------------------------------------ leitura

    public IReadOnlyList<TestRecord> LoadSince(DateTime since, int max = 200)
    {
        using var c = Open();
        var list = new List<TestRecord>();
        using (var cmd = Cmd(c, null, """
            SELECT id, numero, data_hora, operador, amostra, material, direcao, largura_mm, gramatura_gm2, espessura_um,
                   abertura_mm, fim, fmax_n, x_fmax_mm, x_queda_mm, curso_mm, duracao_s, perto_garra, tara_n, firmware,
                   gui, celula_cap_g, taxa_sps, calibracao_n
            FROM ensaio WHERE data_hora >= @since ORDER BY data_hora DESC, id DESC LIMIT @max;
            """))
        {
            Add(cmd, "@since", since.ToString(TsFormat, CultureInfo.InvariantCulture));
            Add(cmd, "@max", max);
            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                var sample = new SampleInfo(Str(rd, 3), Str(rd, 4), Str(rd, 5), Str(rd, 6), Dbl(rd, 7) ?? 0, Dbl(rd, 8), Dbl(rd, 9));
                list.Add(new TestRecord
                {
                    StoreId = Lng(rd, 0),
                    Number = (int)(Lng(rd, 1) ?? 0),
                    Timestamp = DateTime.ParseExact(Str(rd, 2), TsFormat, CultureInfo.InvariantCulture),
                    Sample = sample,
                    GapMm = (int)(Lng(rd, 10) ?? 0),
                    End = Str(rd, 11),
                    FmaxN = Dbl(rd, 12) ?? 0,
                    XFmaxMm = Dbl(rd, 13) ?? 0,
                    XDropMm = Dbl(rd, 14) ?? 0,
                    TravelMm = Dbl(rd, 15) ?? 0,
                    DurationS = Dbl(rd, 16) ?? 0,
                    NearGrip = Lng(rd, 17) == 1,
                    Meta = new TestMeta(rd.IsDBNull(19) ? null : Str(rd, 19), rd.IsDBNull(20) ? null : Str(rd, 20),
                        (int?)Lng(rd, 21), (int?)Lng(rd, 22), Dbl(rd, 18), Lng(rd, 23) is long cn ? (uint?)cn : null),
                });
            }
        }

        list.Reverse();
        for (var k = 0; k < list.Count; k++)
        {
            list[k] = WithCurve(list[k], LoadCurve(c, list[k].StoreId!.Value));
        }

        return list;
    }

    private static TestRecord WithCurve(TestRecord r, IReadOnlyList<CurvePoint> curve) => new()
    {
        StoreId = r.StoreId, Number = r.Number, Timestamp = r.Timestamp, Sample = r.Sample, GapMm = r.GapMm, End = r.End,
        FmaxN = r.FmaxN, XFmaxMm = r.XFmaxMm, XDropMm = r.XDropMm, TravelMm = r.TravelMm, DurationS = r.DurationS,
        NearGrip = r.NearGrip, Meta = r.Meta, Curve = curve,
    };

    private static List<CurvePoint> LoadCurve(DbConnection c, long id)
    {
        var pts = new List<CurvePoint>();
        using var cmd = Cmd(c, null, "SELECT d_mm, f_n, bruto, t_us FROM curva WHERE ensaio_id = @id ORDER BY i;");
        Add(cmd, "@id", id);
        using var rd = cmd.ExecuteReader();
        while (rd.Read())
        {
            pts.Add(new CurvePoint(Dbl(rd, 0) ?? 0, Dbl(rd, 1) ?? 0, (int?)Lng(rd, 2), Lng(rd, 3) is long t ? (ulong)t : null));
        }

        return pts;
    }

    /// <summary>Quantos ensaios há no banco.</summary>
    public long Count()
    {
        using var c = Open();
        return Convert.ToInt64(Scalar(c, "SELECT COUNT(*) FROM ensaio;"), CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------------------------------------ calibrações

    /// <summary>Guarda uma calibração no histórico. Não repete o mesmo número (devolve false se já existe).</summary>
    public bool AddCalibration(CalibrationRecord k)
    {
        using var c = Open();
        using (var chk = Cmd(c, null, "SELECT COUNT(*) FROM calibracao WHERE numero = @n AND span = @span AND zero = @zero;"))
        {
            Add(chk, "@n", (long)k.Number);
            Add(chk, "@span", k.SpanRaw);
            Add(chk, "@zero", k.ZeroRaw);
            if (Convert.ToInt64(chk.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
            {
                return false;
            }
        }

        using var cmd = Cmd(c, null, """
            INSERT INTO calibracao (numero, data_hora_pico, registrado_em, operador, massa_g, zero, span, contagens_kgf,
                                    capacidade_g, taxa_sps, firmware)
            VALUES (@n, @pico, @reg, @op, @massa, @zero, @span, @cpk, @cap, @sps, @fw);
            """);
        Add(cmd, "@n", (long)k.Number);
        Add(cmd, "@pico", k.PicoTime?.ToString(TsFormat, CultureInfo.InvariantCulture));
        Add(cmd, "@reg", k.RecordedAt.ToString(TsFormat, CultureInfo.InvariantCulture));
        Add(cmd, "@op", k.Operator ?? "");
        Add(cmd, "@massa", k.MassG);
        Add(cmd, "@zero", k.ZeroRaw);
        Add(cmd, "@span", k.SpanRaw);
        Add(cmd, "@cpk", k.CountsPerKgf);
        Add(cmd, "@cap", k.CapacityG);
        Add(cmd, "@sps", k.Sps);
        Add(cmd, "@fw", k.Firmware);
        cmd.ExecuteNonQuery();
        return true;
    }

    /// <summary>As calibrações do histórico, a mais recente primeiro.</summary>
    public IReadOnlyList<CalibrationRecord> LoadCalibrations(int max = 50)
    {
        using var c = Open();
        using var cmd = Cmd(c, null, """
            SELECT numero, data_hora_pico, registrado_em, operador, massa_g, zero, span, contagens_kgf, capacidade_g,
                   taxa_sps, firmware
            FROM calibracao ORDER BY registrado_em DESC, id DESC LIMIT @max;
            """);
        Add(cmd, "@max", max);
        using var rd = cmd.ExecuteReader();
        var list = new List<CalibrationRecord>();
        while (rd.Read())
        {
            list.Add(new CalibrationRecord((uint)(Lng(rd, 0) ?? 0),
                rd.IsDBNull(1) ? null : DateTime.ParseExact(Str(rd, 1), TsFormat, CultureInfo.InvariantCulture),
                DateTime.ParseExact(Str(rd, 2), TsFormat, CultureInfo.InvariantCulture), Str(rd, 3), (int)(Lng(rd, 4) ?? 0),
                (int)(Lng(rd, 5) ?? 0), (int)(Lng(rd, 6) ?? 0), Dbl(rd, 7) ?? 0, (int)(Lng(rd, 8) ?? 0),
                (int)(Lng(rd, 9) ?? 0), rd.IsDBNull(10) ? null : Str(rd, 10)));
        }

        return list;
    }

    // ------------------------------------------------------------------------------------------------ CSV antigo e cópia

    /// <summary>
    /// Importa, uma única vez, os ensaios gravados em CSV antes do banco (pasta Documentos\TracaoGui). Os arquivos CSV
    /// não são apagados. Devolve quantos ensaios entraram (0 se já tinha sido feito ou se não há CSV).
    /// </summary>
    public int ImportCsvOnce(ResultsCsvStore csv)
    {
        if (GetMeta("csv_importado") != null)
        {
            return 0;
        }

        var n = 0;
        if (File.Exists(csv.ResultsPath))
        {
            foreach (var r in csv.LoadSince(DateTime.MinValue, int.MaxValue))
            {
                Insert(r, "csv");
                n++;
            }
        }

        SetMeta("csv_importado", DateTime.Now.ToString(TsFormat, CultureInfo.InvariantCulture) + $" ({n} ensaios)");
        return n;
    }

    /// <summary>
    /// Cópia de segurança fechada (VACUUM INTO) em <paramref name="folder"/>, no máximo uma por dia: tracao_AAAAMMDD.db.
    /// Uma cópia fechada pode ficar no OneDrive sem risco. Devolve o caminho da cópia nova, ou null se a de hoje já existe.
    /// </summary>
    public string? BackupDaily(string folder, DateTime? now = null)
    {
        var day = (now ?? DateTime.Now).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"tracao_{day}.db");
        if (File.Exists(path))
        {
            return null;
        }

        using var c = Open();
        using var cmd = Cmd(c, null, "VACUUM INTO @path;");
        Add(cmd, "@path", path);
        cmd.ExecuteNonQuery();
        return path;
    }

    public string? GetMeta(string key)
    {
        using var c = Open();
        using var cmd = Cmd(c, null, "SELECT valor FROM meta WHERE chave = @k;");
        Add(cmd, "@k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetMeta(string key, string value)
    {
        using var c = Open();
        using var cmd = Cmd(c, null, "INSERT INTO meta (chave, valor) VALUES (@k, @v) ON CONFLICT (chave) DO UPDATE SET valor = excluded.valor;");
        Add(cmd, "@k", key);
        Add(cmd, "@v", value);
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------------------------------------------------ ADO.NET

    private DbConnection Open()
    {
        var c = _connect(DbPath);
        if (c.State != ConnectionState.Open)
        {
            c.Open();
        }

        Exec(c, "PRAGMA foreign_keys = ON;", null);
        return c;
    }

    private static DbCommand Cmd(DbConnection c, DbTransaction? tx, string sql)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        return cmd;
    }

    private static void Exec(DbConnection c, string sql, DbTransaction? tx)
    {
        using var cmd = Cmd(c, tx, sql);
        cmd.ExecuteNonQuery();
    }

    private static object? Scalar(DbConnection c, string sql, DbTransaction? tx = null)
    {
        using var cmd = Cmd(c, tx, sql);
        return cmd.ExecuteScalar();
    }

    private static DbParameter Add(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
        return p;
    }

    private static string Str(DbDataReader rd, int i) => rd.IsDBNull(i) ? "" : Convert.ToString(rd.GetValue(i), CultureInfo.InvariantCulture) ?? "";

    // GetDouble/GetInt64 (e não GetValue): alguns provedores devolvem REAL como float de 32 bits em GetValue
    private static double? Dbl(DbDataReader rd, int i) => rd.IsDBNull(i) ? null : rd.GetDouble(i);

    private static long? Lng(DbDataReader rd, int i) => rd.IsDBNull(i) ? null : rd.GetInt64(i);
}
