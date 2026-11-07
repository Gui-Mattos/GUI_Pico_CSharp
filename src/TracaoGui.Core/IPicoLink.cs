namespace TracaoGui.Core;

/// <summary>
/// Canal de texto (linhas) com a Pico. Hoje é a porta USB CDC (COM); amanhã pode ser outro meio
/// (por exemplo, um escravo Modbus) sem mudar as telas.
/// Os eventos são disparados em THREAD SECUNDÁRIA: a tela precisa passar os dados para a thread da UI.
/// </summary>
public interface IPicoLink : IDisposable
{
    bool IsOpen { get; }

    /// <summary>Uma linha completa recebida (sem \r nem \n).</summary>
    event Action<string>? LineReceived;

    /// <summary>Falha de entrada/saída da porta (cabo removido, porta tomada por outro programa etc.).</summary>
    event Action<string>? Error;

    void Open(string portName);

    void Close();

    /// <summary>Envia uma linha de comando (o terminador é acrescentado aqui).</summary>
    void SendLine(string line);
}
