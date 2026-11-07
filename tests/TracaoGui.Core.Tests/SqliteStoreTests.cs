using TracaoGui.Core.Protocol;
using TracaoGui.Core.Results;

namespace TracaoGui.Core.Tests;

/// <summary>Banco SQLite dos ensaios (Results/SqliteResultsStore). Cada teste usa um arquivo temporário próprio.</summary>
public sealed class SqliteStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "tracao_db_" + Guid.NewGuid().ToString("N"));
    private string Db => Path.Combine(_dir, "tracao.db");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static TestRecord Record(int n, DateTime ts, string end = "ruptura", int points = 400, double fmax = 150.25)
    {
        var curve = Enumerable.Range(0, points)
            .Select(i => new CurvePoint(i * 0.0042, fmax * Math.Sin(i * Math.PI / points), 100000 + i, 1_000_000UL + (ulong)i * 12500))
            .ToList();
        var r = new ResultMsg(0, end, fmax, 1.2345, 1.4567, 1.5, 22000, 180);
        return TestRecord.FromResult(n, ts, new SampleInfo("Ana", $"A-{n:00}", "kraft", "MD", 15, 80, 110), r, curve,
            new TestMeta("v0.6.1", "0.7.0", 36000, 80, 0.284, 3));
    }

    [Fact]
    public void Append_LoadSince_RoundTrip_WithCurveAndMeta()
    {
        var store = new SqliteResultsStore(Db);
        var t0 = new DateTime(2026, 11, 9, 14, 30, 5, 123);
        var a = Record(1, t0);
        store.Append(a);
        Assert.NotNull(a.StoreId);
        store.Append(Record(2, t0.AddMinutes(3), end: "curso_maximo", points: 3));

        var all = store.LoadSince(new DateTime(2026, 11, 9));
        Assert.Equal(2, all.Count);
        var r = all[0];                                       // ordem cronológica
        Assert.Equal(1, r.Number);
        Assert.Equal(t0, r.Timestamp);
        Assert.Equal("A-01", r.Sample.SampleId);
        Assert.Equal(80.0, r.Sample.GrammageGm2!.Value, 9);
        Assert.Equal(180, r.GapMm);
        Assert.Equal(150.25, r.FmaxN, 9);
        Assert.Equal(1.4567, r.XDropMm, 9);
        Assert.Equal(22.0, r.DurationS, 9);
        Assert.True(r.Ruptured);
        Assert.Equal("v0.6.1", r.Meta!.Firmware);
        Assert.Equal(36000, r.Meta.CellCapacityG);
        Assert.Equal(0.284, r.Meta.TareN!.Value, 9);
        Assert.Equal(3u, r.Meta.CalibrationNumber);
        Assert.Equal(400, r.Curve.Count);
        Assert.Equal(a.Curve[123], r.Curve[123]);              // d, F, bruto e tempo
        Assert.Equal(a.TeaJm2!.Value, r.TeaJm2!.Value, 9);     // grandezas derivadas iguais depois de reler
        Assert.False(all[1].Ruptured);
        Assert.Equal(3, all[1].Curve.Count);

        Assert.Empty(store.LoadSince(new DateTime(2026, 11, 10)));
        var last = Assert.Single(store.LoadSince(DateTime.MinValue, max: 1));
        Assert.Equal(2, last.Number);                          // o mais recente
    }

    [Fact]
    public void UpdateFlags_PersistsNearGrip()
    {
        var store = new SqliteResultsStore(Db);
        var r = Record(1, new DateTime(2026, 11, 9, 10, 0, 0));
        store.Append(r);
        r.NearGrip = true;
        Assert.True(store.UpdateFlags(r));

        // a visão v_ensaio calcula as grandezas da norma direto no SQL (relatórios na intranet)
        using (var c = SqliteConnections.Open(Db))
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT resistencia_knm, indice_nmg, deformacao_pct, valido FROM v_ensaio;";
            using var rd = cmd.ExecuteReader();
            Assert.True(rd.Read());
            Assert.Equal(r.TensileKnM, rd.GetDouble(0), 9);
            Assert.Equal(r.TensileIndex!.Value, rd.GetDouble(1), 9);
            Assert.Equal(r.StrainPct, rd.GetDouble(2), 9);
            Assert.Equal(0L, rd.GetInt64(3));                    // perto da garra: não vale
        }

        var again = new SqliteResultsStore(Db).LoadSince(DateTime.MinValue);   // reabrir o arquivo
        Assert.True(again[0].NearGrip);
        Assert.False(again[0].Valid);

        // sem a chave do banco: acha pela data/hora e número
        var copy = again[0];
        copy.StoreId = null;
        copy.NearGrip = false;
        Assert.True(store.UpdateFlags(copy));
        Assert.False(store.LoadSince(DateTime.MinValue)[0].NearGrip);
    }

    [Fact]
    public void ImportCsvOnce_BringsOldResults_OnlyOnce()
    {
        var csvDir = Path.Combine(_dir, "csv");
        var csv = new ResultsCsvStore(csvDir);
        csv.Append(Record(1, new DateTime(2026, 10, 30, 9, 0, 0)));
        csv.Append(Record(2, new DateTime(2026, 10, 30, 9, 5, 0)));

        var store = new SqliteResultsStore(Db);
        Assert.Equal(2, store.ImportCsvOnce(csv));
        Assert.Equal(0, store.ImportCsvOnce(csv));             // segunda vez: nada
        Assert.Equal(2, store.Count());
        var r = store.LoadSince(DateTime.MinValue);
        Assert.Equal("A-02", r[1].Sample.SampleId);
        Assert.Equal(400, r[0].Curve.Count);                   // a curva do CSV veio junto
        Assert.Null(r[0].Curve[0].Raw);                        // o CSV não tinha a leitura bruta
        Assert.Contains("2 ensaios", store.GetMeta("csv_importado"));

        var empty = new SqliteResultsStore(Path.Combine(_dir, "outro.db"));
        Assert.Equal(0, empty.ImportCsvOnce(new ResultsCsvStore(Path.Combine(_dir, "nada"))));
    }

    [Fact]
    public void BackupDaily_OneCopyPerDay_AndCopyIsReadable()
    {
        var store = new SqliteResultsStore(Db);
        store.Append(Record(1, new DateTime(2026, 11, 9, 10, 0, 0)));
        var bk = Path.Combine(_dir, "backup");
        var day = new DateTime(2026, 11, 9, 18, 0, 0);
        var path = store.BackupDaily(bk, day);
        Assert.NotNull(path);
        Assert.True(File.Exists(path));
        Assert.Null(store.BackupDaily(bk, day.AddHours(2)));   // mesmo dia
        Assert.NotNull(store.BackupDaily(bk, day.AddDays(1)));
        var copy = new SqliteResultsStore(path!);
        Assert.Equal(1, copy.Count());
    }

    [Fact]
    public void Calibrations_History_NoDuplicates()
    {
        var store = new SqliteResultsStore(Db);
        var k1 = new CalibrationRecord(1, new DateTime(2026, 11, 7, 14, 0, 0), new DateTime(2026, 11, 7, 14, 0, 2), "Gui",
            20000, -33670, 8_300_000, 416683.5, 36000, 80, "v0.6.2");
        Assert.True(store.AddCalibration(k1));
        Assert.False(store.AddCalibration(k1 with { RecordedAt = k1.RecordedAt.AddSeconds(5) }));   // a mesma, vista de novo
        Assert.True(store.AddCalibration(k1 with { Number = 2, PicoTime = null, SpanRaw = 8_310_000,
            RecordedAt = new DateTime(2026, 11, 8, 9, 0, 0) }));
        var h = store.LoadCalibrations();
        Assert.Equal(2, h.Count);
        Assert.Equal(2u, h[0].Number);                         // mais recente primeiro
        Assert.Null(h[0].PicoTime);                            // gravada sem data (pelo terminal)
        Assert.Equal(k1, h[1]);
    }

    [Fact]
    public void SchemaV1_IsMigrated_KeepingData()
    {
        var store = new SqliteResultsStore(Db);
        store.Append(Record(1, new DateTime(2026, 11, 7, 10, 0, 0)));
        using (var c = SqliteConnections.Open(Db))   // volta o arquivo para o esquema 1 (como a GUI v0.7.0 deixou)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "DROP TABLE calibracao; ALTER TABLE ensaio DROP COLUMN calibracao_n; PRAGMA user_version = 1;";
            cmd.ExecuteNonQuery();
        }

        var again = new SqliteResultsStore(Db);
        var r = Assert.Single(again.LoadSince(DateTime.MinValue));
        Assert.Equal(400, r.Curve.Count);
        Assert.Null(r.Meta!.CalibrationNumber);
        Assert.True(again.AddCalibration(new CalibrationRecord(1, null, DateTime.Now, "", 20000, 0, 1, 1, 36000, 80, null)));
    }

    [Fact]
    public void NewerSchema_IsRefused()
    {
        _ = new SqliteResultsStore(Db);
        using (var c = SqliteConnections.Open(Db))
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA user_version = 99;";
            cmd.ExecuteNonQuery();
        }

        Assert.Throws<InvalidDataException>(() => new SqliteResultsStore(Db));
    }
}
