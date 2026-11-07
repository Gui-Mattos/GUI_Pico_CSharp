using System.Text.Json;

namespace TracaoGui.Core.Protocol;

/// <summary>
/// Mensagens do protocolo JSON v1 (Firmware_pico2/docs/protocolo-json-v1.md). Uma linha JSON = uma mensagem.
/// Campos desconhecidos são ignorados; campo ausente vira o valor padrão (compatível com versões futuras).
/// </summary>
public abstract record PicoJsonMessage;

public sealed record HelloMsg(int Proto, string Device, string Firmware, int CapacityG, int Sps, int StepsPerMm,
    int RefOpenMm, int GapMinMm, int GapMaxMm) : PicoJsonMessage;

/// <summary>Amostra a 80 Hz. Força em N, posições em mm. Nulos: sem calibração, sem referência ou fora do ensaio.</summary>
public sealed record SampleMsg(uint Seq, ulong TimeUs, double? ForceN, int Raw, double? XMm, double? DMm) : PicoJsonMessage;

/// <summary>Entradas filtradas: true = acionada (NF com fio rompido também aparece como acionada).</summary>
public sealed record InputsState(bool Reference, bool LimitMin, bool LimitMax, bool EmergencyStop);

public sealed record StatusMsg(
    uint Ms,
    int State,
    string Phase,
    bool Moving,
    bool Referenced,
    double? GapMm,
    int GapSetMm,
    bool GripsClosed,
    InputsState Inputs,
    int Faults,
    int LoadCellStatus,
    bool Calibrated,
    double? ForceN,
    bool Link,
    uint? TestMs,
    double? TareN = null) : PicoJsonMessage;   // força descontada pela tara (N); null em firmware sem tara ou sem calibração

public sealed record StateEventMsg(uint Ms, int From, int To) : PicoJsonMessage;

public sealed record FaultEventMsg(uint Ms, string Code, int Bit) : PicoJsonMessage;

public sealed record ResultMsg(uint Ms, string End, double FmaxN, double XFmaxMm, double XDropMm, double TravelMm,
    uint DurationMs, int GapMm) : PicoJsonMessage
{
    public bool Ruptured => End == "ruptura";
}

/// <summary>Estado da calibração da célula (resposta a cal_info e a cada comando "cal"), firmware v0.6.2.</summary>
public sealed record CalInfoMsg(
    int CapacityG,
    int Sps,
    bool Valid,
    int MassG,
    int ZeroRaw,
    int SpanRaw,
    double CountsPerKgf,
    double TareN,
    bool Stored,
    bool Unsaved,
    uint Count,
    IReadOnlyList<uint> Timestamps,
    string? Busy,
    int Progress,
    int Of,
    bool MassSet,
    int MassSelectedG,
    bool ZeroDone) : PicoJsonMessage
{
    /// <summary>Data/hora local da calibração i (0 = a mais recente); null se não há ou se foi gravada sem data.</summary>
    public DateTime? When(int i) =>
        i < Timestamps.Count && Timestamps[i] != 0 ? DateTimeOffset.FromUnixTimeSeconds(Timestamps[i]).LocalDateTime : null;
}

public sealed record AckMsg(uint Id, string Command, bool Ok, int Result, string? Why) : PicoJsonMessage;

public static class PicoJsonParser
{
    /// <summary>Interpreta uma linha. Devolve null se a linha não for JSON do protocolo (texto do log, por exemplo).</summary>
    public static PicoJsonMessage? Parse(string line)
    {
        if (string.IsNullOrEmpty(line) || line[0] != '{')
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return Str(r, "t") switch
            {
                "s" => new SampleMsg(U32(r, "seq"), U64(r, "us"), Dbl(r, "f"), I32(r, "raw"), Dbl(r, "x"), Dbl(r, "d")),
                "st" => ParseStatus(r),
                "evt" => Str(r, "e") switch
                {
                    "state" => new StateEventMsg(U32(r, "ms"), I32(r, "from"), I32(r, "to")),
                    "fault" => new FaultEventMsg(U32(r, "ms"), Str(r, "code") ?? "?", I32(r, "bit")),
                    _ => null,
                },
                "res" => new ResultMsg(U32(r, "ms"), Str(r, "end") ?? "?", Dbl(r, "fmax") ?? 0, Dbl(r, "x_fmax") ?? 0,
                    Dbl(r, "x_drop") ?? 0, Dbl(r, "travel") ?? 0, U32(r, "dur_ms"), I32(r, "gap")),
                "cal" => ParseCal(r),
                "ack" => new AckMsg(U32(r, "id"), Str(r, "c") ?? "?", Bool(r, "ok"), I32(r, "res"), Str(r, "why")),
                "hello" => new HelloMsg(I32(r, "proto"), Str(r, "dev") ?? "?", Str(r, "fw") ?? "?", I32(r, "cap_g"),
                    I32(r, "sps"), I32(r, "steps_mm"), I32(r, "ref_open_mm"), I32(r, "gap_min"), I32(r, "gap_max")),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static CalInfoMsg ParseCal(JsonElement r)
    {
        var ts = new List<uint>();
        if (r.TryGetProperty("ts", out var a) && a.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in a.EnumerateArray())
            {
                ts.Add(e.ValueKind == JsonValueKind.Number && e.TryGetUInt32(out var v) ? v : 0u);
            }
        }

        return new CalInfoMsg(I32(r, "cap_g"), I32(r, "sps"), Bool(r, "valid"), I32(r, "mass_g"), I32(r, "zero"),
            I32(r, "span"), Dbl(r, "cpk") ?? 0, Dbl(r, "tare") ?? 0, Bool(r, "stored"), Bool(r, "unsaved"), U32(r, "n"), ts,
            Str(r, "busy"), I32(r, "prog"), I32(r, "of"), Bool(r, "mass_set"), I32(r, "mass_sel_g"), Bool(r, "zero_ok"));
    }

    private static StatusMsg ParseStatus(JsonElement r)
    {
        var inputs = new InputsState(false, false, false, false);
        if (r.TryGetProperty("in", out var i) && i.ValueKind == JsonValueKind.Object)
        {
            inputs = new InputsState(Bool(i, "ref"), Bool(i, "lmin"), Bool(i, "lmax"), Bool(i, "estop"));
        }

        uint? testMs = r.TryGetProperty("t_test", out var tt) && tt.ValueKind == JsonValueKind.Number && tt.TryGetUInt32(out var v)
            ? v
            : null;

        return new StatusMsg(U32(r, "ms"), I32(r, "state"), Str(r, "phase") ?? "", Bool(r, "mv"), Bool(r, "ref"),
            Dbl(r, "gap"), I32(r, "gap_set"), Bool(r, "grips"), inputs, I32(r, "flt"), I32(r, "lc"), Bool(r, "cal"),
            Dbl(r, "f"), Bool(r, "link"), testMs, Dbl(r, "tare"));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;

    private static double? Dbl(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : null;

    private static int I32(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v) ? v : 0;

    private static uint U32(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetUInt32(out var v) ? v : 0;

    private static ulong U64(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetUInt64(out var v) ? v : 0;
}

/// <summary>Monta as linhas enviadas à Pico. Números com ponto decimal (cultura invariante).</summary>
public static class JsonCommands
{
    public const string Reference = "ref";
    public const string GotoGap = "goto";
    public const string Clamp = "clamp";
    public const string Test = "test";
    public const string Abort = "abort";
    public const string Return = "return";
    public const string OpenGrips = "open";
    public const string Ack = "ack";
    public const string Hello = "hello";
    public const string Status = "status";
    public const string JogStop = "jog_stop";
    public const string Tare = "tare";
    public const string CalInfo = "cal_info";

    /// <summary>Linha do CLI de calibração (só show, cap, rate, tare, cal ...). <paramref name="unixTs"/> vai no "cal save".</summary>
    public static string Cal(uint id, string line, long? unixTs = null)
    {
        var esc = line.Replace("\\", "").Replace("\"", "");
        var ts = unixTs is long t ? $",\"ts\":{t}" : "";
        return $"{{\"t\":\"cmd\",\"id\":{id},\"c\":\"cal\",\"line\":\"{esc}\"{ts}}}";
    }

    public static string Command(uint id, string c) => $"{{\"t\":\"cmd\",\"id\":{id},\"c\":\"{c}\"}}";

    public static string Gap(uint id, int mm) => $"{{\"t\":\"cmd\",\"id\":{id},\"c\":\"gap\",\"mm\":{mm}}}";

    public static string Jog(uint id, int dir, double mmPerMin)
    {
        var v = Math.Round(mmPerMin, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return $"{{\"t\":\"cmd\",\"id\":{id},\"c\":\"jog\",\"dir\":{(dir >= 0 ? 1 : -1)},\"v\":{v}}}";
    }

    public static string Heartbeat(uint id) => $"{{\"t\":\"hb\",\"id\":{id}}}";
}

public static class FaultNames
{
    public static readonly (int Bit, string Name)[] All =
    {
        (1, "Limite mínimo (ou fio rompido)"),
        (2, "Limite máximo (ou fio rompido)"),
        (4, "Parada de emergência"),
        (8, "Sobrecarga da célula"),
        (16, "Subfluxo do gerador de passos"),
        (32, "Amostra ausente"),
    };

    public static IReadOnlyList<string> Describe(int mask) =>
        All.Where(f => (mask & f.Bit) != 0).Select(f => f.Name).ToList();
}

public static class AckReasons
{
    /// <summary>Texto em português para o motivo enviado pela Pico (códigos ASCII do protocolo).</summary>
    public static string Describe(string? why) => why switch
    {
        null => "aceito",
        "recusado_no_estado" => "recusado no estado atual",
        "estado_ou_sentido_bloqueado" => "sentido bloqueado pela segurança",
        "causa_ainda_presente" => "a causa da falha ainda está presente",
        "parametro_invalido" => "parâmetro inválido",
        "velocidade_fora_da_faixa" => "velocidade fora da faixa",
        "fora_da_faixa_ou_ocupado" => "valor fora da faixa ou carro em movimento",
        "ocupado" or "carro_ocupado" => "carro ocupado",
        "linha_longa" => "linha longa demais",
        "json_invalido" => "mensagem mal formada",
        "comando_desconhecido" => "comando desconhecido pelo firmware (grave a versão mais nova)",
        "comando_de_calibracao_invalido" => "comando de calibração inválido",
        "linha_invalida" => "comando de calibração vazio ou longo demais",
        "garras_fechadas" => "abra as garras antes (não se tara com a amostra presa)",
        "sem_calibracao" => "a célula de carga não está calibrada",
        "celula_sem_leitura" => "a célula de carga está sem leitura válida",
        "tara_fora_da_faixa" => "leitura longe demais do zero da calibração (mais de 4 % da capacidade): há carga na célula ou é preciso recalibrar",
        _ => why.Replace('_', ' '),
    };
}
