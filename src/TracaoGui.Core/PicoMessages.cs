namespace TracaoGui.Core;

/// <summary>Uma linha da Pico já interpretada.</summary>
public abstract record PicoMessage
{
}

/// <summary>Linha periódica (a cada 500 ms): t=... ms estado=... hx711=... bruto=... [F=... kgf].</summary>
public sealed record TelemetryMessage(long TickMs, int State, int Hx711Status, long RawCounts, double? ForceKgf) : PicoMessage;

/// <summary>"estado 3 -> 4".</summary>
public sealed record StateChangeMessage(int From, int To) : PicoMessage;

/// <summary>"FALHA: nome-da-falha".</summary>
public sealed record FaultMessage(string Name) : PicoMessage;

/// <summary>"motivo: texto".</summary>
public sealed record FaultReasonMessage(string Reason) : PicoMessage;

/// <summary>Resposta do comando st.</summary>
public sealed record StatusMessage(
    int State,
    string Phase,
    int GapMm,
    bool Referenced,
    double PositionMm,
    bool GripsClosed,
    bool AtGap,
    string? Error) : PicoMessage;

/// <summary>"ENSAIO CONCLUIDO: ...".</summary>
public sealed record TestResultMessage(
    string End,
    bool Ruptured,
    double FmaxN,
    double FmaxKgf,
    double PositionAtFmaxMm,
    double PositionAtDropMm,
    double TravelMm) : PicoMessage;

/// <summary>"comando N: aceito" ou "comando N: RECUSADO neste estado".</summary>
public sealed record CommandResultMessage(int Command, bool Accepted) : PicoMessage;

/// <summary>"jog recusado (motivo)".</summary>
public sealed record JogRefusedMessage(string Reason) : PicoMessage;

/// <summary>"jog encerrado".</summary>
public sealed record JogEndedMessage : PicoMessage
{
}

/// <summary>Qualquer outra linha (ajuda, respostas de in, show, cal etc.).</summary>
public sealed record UnknownMessage(string Line) : PicoMessage;
