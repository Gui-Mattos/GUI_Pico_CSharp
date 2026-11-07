namespace TracaoGui.Core;

/// <summary>
/// Último estado conhecido da máquina, montado a partir das linhas recebidas. Imutável: a sessão cria um novo
/// a cada mudança, então a tela pode ler sem travar. Campo nulo = ainda não informado pela Pico.
/// </summary>
public sealed record MachineSnapshot
{
    public const double StandardGravity = 9.80665;

    public int? State { get; init; }
    public int? Hx711Status { get; init; }
    public long? RawCounts { get; init; }

    /// <summary>Nulo enquanto a célula não está calibrada (a telemetria vem sem o campo F=).</summary>
    public double? ForceKgf { get; init; }

    public double? ForceN => ForceKgf * StandardGravity;

    public DateTime? LastTelemetryUtc { get; init; }

    // Preenchidos pela resposta do comando "st":
    public string? Phase { get; init; }
    public int? GapMm { get; init; }
    public bool? Referenced { get; init; }
    public double? PositionMm { get; init; }
    public bool? GripsClosed { get; init; }
    public bool? AtGap { get; init; }
    public string? StatusError { get; init; }

    public string? LastFault { get; init; }
    public string? LastFaultReason { get; init; }
    public TestResultMessage? LastTestResult { get; init; }
}
