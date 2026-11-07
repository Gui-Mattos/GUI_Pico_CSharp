namespace TracaoGui.Core;

/// <summary>Estados da máquina. Os números são os do firmware (registrador Modbus 100): 6 = Concluído, 7 = Retorno.</summary>
public enum MachineStateCode
{
    Inicializacao = 0,
    NaoReferenciado = 1,
    Referenciando = 2,
    Pronto = 3,
    Fixando = 4,
    Ensaio = 5,
    Concluido = 6,
    Retorno = 7,
    Falha = 8,
}

public static class MachineStateNames
{
    public static string Name(int code) => code switch
    {
        0 => "Inicialização",
        1 => "Não referenciado",
        2 => "Referenciando",
        3 => "Pronto",
        4 => "Fixando",
        5 => "Ensaio",
        6 => "Concluído",
        7 => "Retorno",
        8 => "FALHA",
        _ => $"Desconhecido ({code})",
    };
}

/// <summary>Status do HX711 informado no campo hx711= da telemetria (enum lc_status_t do firmware).</summary>
public static class Hx711StatusNames
{
    public static string Name(int code) => code switch
    {
        0 => "OK",
        1 => "sem dados",
        2 => "sem resposta (timeout)",
        3 => "saturado",
        4 => "leitura congelada",
        _ => $"desconhecido ({code})",
    };
}
