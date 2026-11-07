using TracaoGui.Core.Protocol;
using TracaoGui.Core.Results;

namespace TracaoGui.Core.Tests;

public class PicoJsonParserTests
{
    [Fact]
    public void Sample_WithNulls()
    {
        var m = PicoJsonParser.Parse("{\"t\":\"s\",\"seq\":42,\"us\":123456789,\"f\":12.346,\"raw\":-1234,\"x\":null,\"d\":1.2500}");
        var s = Assert.IsType<SampleMsg>(m);
        Assert.Equal(42u, s.Seq);
        Assert.Equal(123456789ul, s.TimeUs);
        Assert.Equal(12.346, s.ForceN!.Value, 6);
        Assert.Equal(-1234, s.Raw);
        Assert.Null(s.XMm);
        Assert.Equal(1.25, s.DMm!.Value, 6);
    }

    [Fact]
    public void Status_FullLine()
    {
        const string line = "{\"t\":\"st\",\"ms\":512300,\"state\":5,\"phase\":\"ensaio\",\"mv\":true,\"ref\":true,\"gap\":182.313," +
                            "\"gap_set\":180,\"grips\":true,\"in\":{\"ref\":false,\"lmin\":true,\"lmax\":false,\"estop\":false}," +
                            "\"flt\":9,\"lc\":0,\"cal\":true,\"f\":12.431,\"link\":true,\"t_test\":6937}";
        var s = Assert.IsType<StatusMsg>(PicoJsonParser.Parse(line));
        Assert.Equal(5, s.State);
        Assert.Equal("ensaio", s.Phase);
        Assert.True(s.Moving);
        Assert.Equal(182.313, s.GapMm!.Value, 6);
        Assert.Equal(180, s.GapSetMm);
        Assert.True(s.GripsClosed);
        Assert.True(s.Inputs.LimitMin);
        Assert.False(s.Inputs.EmergencyStop);
        Assert.Equal(9, s.Faults);
        Assert.Equal(6937u, s.TestMs);
        Assert.Equal(new[] { "Limite mínimo (ou fio rompido)", "Sobrecarga da célula" }, FaultNames.Describe(s.Faults));
        Assert.Null(s.TareN);   // firmware sem o campo "tare"
    }

    [Fact]
    public void Status_TareField()
    {
        const string line = "{\"t\":\"st\",\"ms\":1,\"state\":3,\"phase\":\"ocioso\",\"mv\":false,\"ref\":true,\"gap\":100," +
                            "\"gap_set\":100,\"grips\":false,\"in\":{\"ref\":false,\"lmin\":false,\"lmax\":false,\"estop\":false}," +
                            "\"flt\":0,\"lc\":0,\"cal\":true,\"f\":0.012,\"tare\":0.284,\"link\":true,\"t_test\":null}";
        var s = Assert.IsType<StatusMsg>(PicoJsonParser.Parse(line));
        Assert.Equal(0.284, s.TareN!.Value, 6);
        Assert.Equal(0.012, s.ForceN!.Value, 6);
        var noCal = Assert.IsType<StatusMsg>(PicoJsonParser.Parse(line.Replace("\"tare\":0.284", "\"tare\":null")));
        Assert.Null(noCal.TareN);
        Assert.Equal("{\"t\":\"cmd\",\"id\":5,\"c\":\"tare\"}", JsonCommands.Command(5, JsonCommands.Tare));
        Assert.Contains("garras", AckReasons.Describe("garras_fechadas"));
        Assert.Contains("4 %", AckReasons.Describe("tara_fora_da_faixa"));
    }

    [Fact]
    public void Status_NotReferenced_HasNullGapAndTestTime()
    {
        var s = Assert.IsType<StatusMsg>(PicoJsonParser.Parse(
            "{\"t\":\"st\",\"ms\":1,\"state\":1,\"phase\":\"ocioso\",\"mv\":false,\"ref\":false,\"gap\":null,\"gap_set\":100," +
            "\"grips\":false,\"in\":{\"ref\":false,\"lmin\":false,\"lmax\":false,\"estop\":false},\"flt\":0,\"lc\":2,\"cal\":false," +
            "\"f\":null,\"link\":false,\"t_test\":null}"));
        Assert.Null(s.GapMm);
        Assert.Null(s.TestMs);
        Assert.Null(s.ForceN);
        Assert.Equal(2, s.LoadCellStatus);
    }

    [Fact]
    public void Events_Result_Ack_Hello()
    {
        var st = Assert.IsType<StateEventMsg>(PicoJsonParser.Parse("{\"t\":\"evt\",\"e\":\"state\",\"ms\":1000,\"from\":3,\"to\":4}"));
        Assert.Equal(3, st.From);
        Assert.Equal(4, st.To);

        var f = Assert.IsType<FaultEventMsg>(PicoJsonParser.Parse("{\"t\":\"evt\",\"e\":\"fault\",\"ms\":5,\"code\":\"limite minimo\",\"bit\":1}"));
        Assert.Equal(1, f.Bit);

        var r = Assert.IsType<ResultMsg>(PicoJsonParser.Parse(
            "{\"t\":\"res\",\"ms\":99,\"end\":\"ruptura\",\"fmax\":123.457,\"x_fmax\":2.5000,\"x_drop\":2.7500,\"travel\":3.0000,\"dur_ms\":9000,\"gap\":180}"));
        Assert.True(r.Ruptured);
        Assert.Equal(123.457, r.FmaxN, 6);
        Assert.Equal(9000u, r.DurationMs);

        var a = Assert.IsType<AckMsg>(PicoJsonParser.Parse(
            "{\"t\":\"ack\",\"id\":17,\"c\":\"clamp\",\"ok\":false,\"res\":1,\"why\":\"recusado_no_estado\"}"));
        Assert.False(a.Ok);
        Assert.Equal(17u, a.Id);
        Assert.Equal("recusado no estado atual", AckReasons.Describe(a.Why));

        var h = Assert.IsType<HelloMsg>(PicoJsonParser.Parse(
            "{\"t\":\"hello\",\"proto\":1,\"dev\":\"tracao-fw\",\"fw\":\"v0.6.0\",\"cap_g\":36000,\"sps\":80,\"steps_mm\":1280,\"ref_open_mm\":300,\"gap_min\":40,\"gap_max\":250}"));
        Assert.Equal(1, h.Proto);
        Assert.Equal(80, h.Sps);
    }

    [Fact]
    public void NonProtocolLines_ReturnNull()
    {
        Assert.Null(PicoJsonParser.Parse("t=500 ms estado=3 hx711=0 bruto=1000"));
        Assert.Null(PicoJsonParser.Parse("{quebrado"));
        Assert.Null(PicoJsonParser.Parse("{\"t\":\"futuro\"}"));
        Assert.Null(PicoJsonParser.Parse(""));
    }
}

public class JsonCommandsTests
{
    [Fact]
    public void Lines_MatchFirmwareFormat()
    {
        Assert.Equal("{\"t\":\"cmd\",\"id\":3,\"c\":\"clamp\"}", JsonCommands.Command(3, JsonCommands.Clamp));
        Assert.Equal("{\"t\":\"cmd\",\"id\":4,\"c\":\"gap\",\"mm\":180}", JsonCommands.Gap(4, 180));
        Assert.Equal("{\"t\":\"cmd\",\"id\":5,\"c\":\"jog\",\"dir\":-1,\"v\":60.5}", JsonCommands.Jog(5, -1, 60.5));
        Assert.Equal("{\"t\":\"cmd\",\"id\":6,\"c\":\"jog\",\"dir\":1,\"v\":120}", JsonCommands.Jog(6, 1, 120));
        Assert.Equal("{\"t\":\"hb\",\"id\":7}", JsonCommands.Heartbeat(7));
        Assert.True(JsonCommands.Jog(1, 1, 299.999).Length < 159);
    }
}

public class ProtocolSessionTests
{
    [Fact]
    public void Open_SendsHelloAndHeartbeat_AndCountsLostSamples()
    {
        var link = new FakeLink();
        using var session = new ProtocolSession(link);
        var text = new List<string>();
        var msgs = new List<PicoJsonMessage>();
        session.TextLineReceived += text.Add;
        session.MessageReceived += msgs.Add;

        session.Open("COM9");
        Thread.Sleep(600);
        lock (link.Sent)
        {
            Assert.Contains(link.Sent, l => l.Contains("\"c\":\"hello\""));
            Assert.True(link.Sent.Count(l => l.StartsWith("{\"t\":\"hb\"")) >= 2);
        }

        link.Receive("{\"t\":\"s\",\"seq\":10,\"us\":1,\"f\":1.0,\"raw\":1,\"x\":null,\"d\":null}");
        link.Receive("{\"t\":\"s\",\"seq\":11,\"us\":2,\"f\":1.0,\"raw\":1,\"x\":null,\"d\":null}");
        link.Receive("{\"t\":\"s\",\"seq\":14,\"us\":3,\"f\":1.0,\"raw\":1,\"x\":null,\"d\":null}");
        link.Receive("estado 3 -> 4");
        Assert.Equal(3, session.SamplesReceived);
        Assert.Equal(2, session.SamplesLost);
        Assert.Equal(new[] { "estado 3 -> 4" }, text);
        Assert.Equal(3, msgs.Count);
        session.Close();
    }

    [Fact]
    public void Jog_IsRenewedUntilStopped()
    {
        var link = new FakeLink();
        using var session = new ProtocolSession(link);
        session.Open("COM9");
        session.StartJog(-1, 60);
        Thread.Sleep(700);
        session.StopJog();
        int jogs;
        lock (link.Sent)
        {
            jogs = link.Sent.Count(l => l.Contains("\"c\":\"jog\""));
            Assert.Contains(link.Sent, l => l.Contains("\"c\":\"jog_stop\""));
        }

        Assert.InRange(jogs, 3, 6);   // imediato + a cada 200 ms
        Thread.Sleep(450);
        lock (link.Sent)
        {
            Assert.Equal(jogs, link.Sent.Count(l => l.Contains("\"c\":\"jog\"")));   // parou de renovar
        }
        session.Close();
    }

    [Fact]
    public void Closed_DoesNotSend()
    {
        var link = new FakeLink();
        using var session = new ProtocolSession(link);
        Assert.Equal(0u, session.Send(JsonCommands.Reference));
        Assert.Empty(link.Sent);
    }
}

public class SimulatorFlowTests
{
    [Fact]
    public void FullTest_FromReferenceToResult()
    {
        using var session = new ProtocolSession(new SimulatedPicoLink(seed: 1));
        var acks = new System.Collections.Concurrent.ConcurrentQueue<AckMsg>();
        StatusMsg? last = null;
        ResultMsg? result = null;
        var points = 0;
        session.MessageReceived += m =>
        {
            switch (m)
            {
                case StatusMsg s: last = s; break;
                case AckMsg a: acks.Enqueue(a); break;
                case ResultMsg r: result = r; break;
                case SampleMsg { DMm: not null }: Interlocked.Increment(ref points); break;
            }
        };

        session.Open(SimulatedPicoLink.PortName);
        Assert.True(WaitFor(() => last?.State == 1, 3000), "NAO_REF");

        session.Send(JsonCommands.Clamp);   // recusado: não referenciado
        Assert.True(WaitFor(() => acks.Any(a => a.Command == "clamp" && !a.Ok), 1000));

        session.Send(JsonCommands.Reference);
        Assert.True(WaitFor(() => last?.State == 3 && last.Referenced && !last.Moving, 8000), "PRONTO");

        session.SendGap(180);
        Assert.True(WaitFor(() => acks.Any(a => a.Command == "gap" && a.Ok), 1000));
        session.Send(JsonCommands.GotoGap);
        Assert.True(WaitFor(() => last is { Moving: false, GapMm: > 179.99 and < 180.01 }, 8000), "na abertura");

        session.Send(JsonCommands.Clamp);
        Assert.True(WaitFor(() => last?.State == 4 && last.GripsClosed, 2000), "FIXANDO");
        Thread.Sleep(600);
        session.Send(JsonCommands.Test);
        Assert.True(WaitFor(() => last?.State == 5, 2000), "ENSAIO");
        Assert.True(WaitFor(() => result != null, 25000), "resultado");
        Assert.True(result!.Ruptured);
        Assert.InRange(result.FmaxN, 120, 180);
        Assert.InRange(result.XDropMm / 180 * 100, 1.0, 3.0);
        Assert.True(points > 300);

        session.Send(JsonCommands.Return);
        Assert.True(WaitFor(() => last?.State == 3 && !last.GripsClosed, 8000), "voltou a PRONTO");
        session.Close();
    }

    [Fact]
    public void Tare_ZeroesForce_OnlyWithGripsOpenAndStopped()
    {
        using var session = new ProtocolSession(new SimulatedPicoLink(seed: 3));
        var acks = new System.Collections.Concurrent.ConcurrentQueue<AckMsg>();
        StatusMsg? last = null;
        session.MessageReceived += m =>
        {
            if (m is StatusMsg s) last = s;
            if (m is AckMsg a) acks.Enqueue(a);
        };
        session.Open(SimulatedPicoLink.PortName);
        Assert.True(WaitFor(() => last?.State == 1, 3000), "NAO_REF");

        // o simulador tem deriva de zero de ~0,32 N; sem tara a leitura média fica perto disso
        Assert.True(WaitFor(() => last is { TareN: 0.0 }, 1000), "sem tara");
        Assert.InRange(last!.ForceN!.Value, 0.15, 0.5);

        session.Send(JsonCommands.Tare);
        Assert.True(WaitFor(() => acks.Any(a => a.Command == "tare" && a.Ok), 1000), "tara aceita");
        Assert.True(WaitFor(() => last is { TareN: > 0.15 and < 0.5 }, 1000), "tara no status");
        Assert.True(WaitFor(() => last is { ForceN: > -0.15 and < 0.15 }, 1000), "força perto de zero");

        // com o carro em movimento: recusa
        session.Send(JsonCommands.Reference);
        Assert.True(WaitFor(() => last?.Moving == true, 2000), "movendo");
        session.Send(JsonCommands.Tare);
        Assert.True(WaitFor(() => acks.Any(a => a.Command == "tare" && !a.Ok), 1000), "recusada em movimento");
        session.Close();
    }

    [Fact]
    public void CalInfo_ParseAndCommand()
    {
        var m = Assert.IsType<CalInfoMsg>(PicoJsonParser.Parse(
            "{\"t\":\"cal\",\"cap_g\":36000,\"sps\":80,\"valid\":true,\"mass_g\":20000,\"zero\":-33670,\"span\":8300000," +
            "\"cpk\":416683.5,\"tare\":0.000,\"stored\":true,\"unsaved\":false,\"n\":4,\"ts\":[1794000000,0,1793000000]," +
            "\"busy\":\"zero\",\"prog\":80,\"of\":160,\"mass_set\":true,\"mass_sel_g\":20000,\"zero_ok\":false}"));
        Assert.Equal(4u, m.Count);
        Assert.Equal("zero", m.Busy);
        Assert.Equal(-33670, m.ZeroRaw);
        Assert.Equal(416683.5, m.CountsPerKgf, 6);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1794000000).LocalDateTime, m.When(0));
        Assert.Null(m.When(1));                                 // gravada sem data
        Assert.NotNull(m.When(2));
        Assert.Null(m.When(3));
        var idle = Assert.IsType<CalInfoMsg>(PicoJsonParser.Parse("{\"t\":\"cal\",\"busy\":null,\"ts\":[0,0,0]}"));
        Assert.Null(idle.Busy);
        Assert.Equal("{\"t\":\"cmd\",\"id\":7,\"c\":\"cal\",\"line\":\"cal save\",\"ts\":1794000000}",
            JsonCommands.Cal(7, "cal save", 1794000000));
        Assert.Equal("{\"t\":\"cmd\",\"id\":8,\"c\":\"cal\",\"line\":\"cal mass 20kg\"}", JsonCommands.Cal(8, "cal mass \"20kg"));
    }

    [Fact]
    public void Simulator_Calibration_CountsAndDates()
    {
        using var session = new ProtocolSession(new SimulatedPicoLink(seed: 4));
        CalInfoMsg? cal = null;
        StatusMsg? last = null;
        var text = new System.Collections.Concurrent.ConcurrentQueue<string>();
        session.MessageReceived += m =>
        {
            if (m is CalInfoMsg c) cal = c;
            if (m is StatusMsg s) last = s;
        };
        session.TextLineReceived += t => text.Enqueue(t);
        session.Open(SimulatedPicoLink.PortName);
        Assert.True(WaitFor(() => last?.State == 1, 3000));
        session.Send(JsonCommands.CalInfo);
        Assert.True(WaitFor(() => cal != null, 1000));
        var before = cal!.Count;

        session.SendCal("cal span");                            // sem zero: recusado em texto
        Assert.True(WaitFor(() => text.Any(t => t.Contains("capture antes o zero")), 1000));
        session.SendCal("cal zero");                            // v0.6.2: o zero vem antes do valor de referência
        Assert.True(WaitFor(() => cal?.Busy == "zero", 1000));
        Assert.True(WaitFor(() => cal is { Busy: null, ZeroDone: true }, 4000));
        session.SendCal("cal mass 20kg");                       // valor lido no indicador com a carga aplicada
        Assert.True(WaitFor(() => cal is { MassSet: true, MassSelectedG: 20000, ZeroDone: true }, 1000));
        session.SendCal("cal span");
        Assert.True(WaitFor(() => cal is { Busy: null, Unsaved: true }, 5000), "calibrado");
        Assert.InRange(cal!.CountsPerKgf, 41000, 42600);        // ~41782 contagens/kgf do simulador
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        session.SendCal("cal save", ts);
        Assert.True(WaitFor(() => cal is { Unsaved: false } && cal.Count == before + 1, 1000), "gravado");
        Assert.Equal((uint)ts, cal!.Timestamps[0]);
        Assert.True(WaitFor(() => text.Any(t => t.Contains($"calibracao numero {before + 1}")), 1000));
        session.SendCal("mov 100");                             // bancada: recusado pelo ack
        session.Close();
    }

    [Fact]
    public void Emergency_LatchesFault_AckNeedsCauseRemoved()
    {
        var sim = new SimulatedPicoLink(seed: 2);
        using var session = new ProtocolSession(sim);
        StatusMsg? last = null;
        var acks = new System.Collections.Concurrent.ConcurrentQueue<AckMsg>();
        session.MessageReceived += m =>
        {
            if (m is StatusMsg s) last = s;
            if (m is AckMsg a) acks.Enqueue(a);
        };
        session.Open(SimulatedPicoLink.PortName);
        Assert.True(WaitFor(() => last?.State == 1, 3000));
        sim.SetEmergency(true);
        Assert.True(WaitFor(() => last?.State == 8 && (last.Faults & 4) != 0 && last.Inputs.EmergencyStop, 2000));
        session.Send(JsonCommands.Ack);
        Assert.True(WaitFor(() => acks.Any(a => a.Command == "ack" && a.Why == "causa_ainda_presente"), 1000));
        sim.SetEmergency(false);
        session.Send(JsonCommands.Ack);
        Assert.True(WaitFor(() => last?.State == 1, 2000));
        session.Close();
    }

    private static bool WaitFor(Func<bool> cond, int timeoutMs)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < end)
        {
            if (cond())
            {
                return true;
            }

            Thread.Sleep(20);
        }

        return cond();
    }
}

public class ResultsTests
{
    private static readonly SampleInfo Sample = new("Ana", "A-01", "kraft", "MD", 15, 80, 110);

    [Fact]
    public void SeriesStats_KnownValues()
    {
        var s = SeriesStats.Of(new[] { 10.0, 12.0, 14.0 });
        Assert.Equal(3, s.Count);
        Assert.Equal(12.0, s.Mean, 9);
        Assert.Equal(2.0, s.StdDev, 9);
        Assert.Equal(100.0 * 2 / 12, s.CvPct, 9);
        Assert.Equal(10.0, s.Min, 9);
        var one = SeriesStats.Of(new[] { 5.0 });
        Assert.True(double.IsNaN(one.StdDev));
        Assert.Equal(0, SeriesStats.Of(Array.Empty<double>()).Count);
    }

    [Fact]
    public void Record_DerivedQuantities()
    {
        // triângulo: força sobe linear de 0 a 150 N em 3 mm -> área = 225 N·mm = 0,225 J
        var curve = Enumerable.Range(0, 301).Select(i => new CurvePoint(i * 0.01, i * 0.5)).ToList();
        var res = new ResultMsg(1, "ruptura", 150, 3, 3, 3.2, 9000, 180);
        var r = TestRecord.FromResult(1, new DateTime(2026, 10, 25, 15, 0, 0), Sample, res, curve);
        Assert.Equal(10.0, r.TensileKnM, 9);                // 150 N / 15 mm
        Assert.Equal(125.0, r.TensileIndex!.Value, 9);      // 1000 * 10 / 80
        Assert.Equal(3.0 / 180 * 100, r.StrainPct, 9);
        Assert.Equal(0.225 / (15e-3 * 180e-3), r.TeaJm2!.Value, 6);   // J / m²
        Assert.True(r.Valid);
        r.NearGrip = true;
        Assert.False(r.Valid);

        var noRupture = TestRecord.FromResult(2, DateTime.Now, Sample, res with { End = "curso_maximo" }, curve);
        Assert.False(noRupture.Valid);
    }

    [Fact]
    public void CsvStore_WritesResultAndCurve()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tracao_csv_" + Guid.NewGuid().ToString("N"));
        var store = new ResultsCsvStore(dir);
        var curve = new List<CurvePoint> { new(0, 0), new(1, 50.5) };
        var r = TestRecord.FromResult(1, new DateTime(2026, 10, 25, 15, 1, 2), Sample with { SampleId = "A;01" },
            new ResultMsg(1, "ruptura", 150.25, 1, 1, 1.2, 9000, 180), curve);
        store.Append(r);
        store.Append(r);
        var lines = File.ReadAllLines(store.ResultsPath);
        Assert.Equal(3, lines.Length);
        Assert.Contains("\"A;01\"", lines[1]);
        Assert.Contains("150,250", lines[1]);
        var curveFile = Path.Combine(store.CurvesFolder, ResultsCsvStore.CurveFileName(r));
        Assert.Equal(new[] { "d_mm;forca_N", "0,0000;0,000", "1,0000;50,500" }, File.ReadAllLines(curveFile));
        Directory.Delete(dir, recursive: true);
    }

    [Fact]
    public void CsvStore_LoadSinceAndUpdateFlags_RoundTrip()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tracao_csv_" + Guid.NewGuid().ToString("N"));
        var store = new ResultsCsvStore(dir);
        var curve = new List<CurvePoint> { new(0, 0), new(0.5, 80.25), new(1, 150) };
        var old = TestRecord.FromResult(7, new DateTime(2026, 10, 24, 9, 0, 0), Sample,
            new ResultMsg(1, "ruptura", 140, 1, 1, 1.1, 8000, 180), curve);
        var a = TestRecord.FromResult(1, new DateTime(2026, 10, 25, 15, 1, 2), Sample with { Operator = "Ana \"A\"; B" },
            new ResultMsg(1, "ruptura", 150.25, 1, 1, 1.2, 9000, 180), curve);
        var b = TestRecord.FromResult(2, new DateTime(2026, 10, 25, 15, 3, 0), Sample with { SampleId = "A-02", GrammageGm2 = null },
            new ResultMsg(1, "curso_maximo", 20, 30, 30, 30, 90000, 180), curve);
        store.Append(old);
        store.Append(a);
        store.Append(b);

        var today = store.LoadSince(new DateTime(2026, 10, 25));
        Assert.Equal(2, today.Count);
        Assert.Equal("Ana \"A\"; B", today[0].Sample.Operator);
        Assert.Equal(150.25, today[0].FmaxN, 9);
        Assert.Equal(180, today[0].GapMm);
        Assert.Equal(3, today[0].Curve.Count);
        Assert.Equal(80.25, today[0].Curve[1].ForceN, 9);
        Assert.True(today[0].Valid);
        Assert.Null(today[1].Sample.GrammageGm2);
        Assert.False(today[1].Ruptured);

        a.NearGrip = true;
        Assert.True(store.UpdateFlags(a));
        var again = store.LoadSince(new DateTime(2026, 10, 25));
        Assert.True(again[0].NearGrip);
        Assert.False(again[0].Valid);
        Assert.False(again[1].NearGrip);
        Assert.Equal(4, File.ReadAllLines(store.ResultsPath).Length);
        Assert.Single(store.LoadSince(new DateTime(2026, 10, 25), max: 1));
        Directory.Delete(dir, recursive: true);
    }
}
