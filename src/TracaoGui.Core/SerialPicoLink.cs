using System.IO.Ports;
using System.Text;

namespace TracaoGui.Core;

/// <summary>
/// Porta serial real (USB CDC da Pico). A velocidade (115200) é ignorada pelo CDC, mas o DTR precisa estar ativo:
/// o firmware só considera a porta "conectada" com DTR ligado.
/// </summary>
public sealed class SerialPicoLink : IPicoLink
{
    private readonly object _writeLock = new();
    private readonly StringBuilder _rx = new();
    private SerialPort? _port;

    public event Action<string>? LineReceived;
    public event Action<string>? Error;

    public bool IsOpen => _port?.IsOpen ?? false;

    /// <summary>Portas disponíveis, em ordem numérica (COM2 antes de COM10).</summary>
    public static string[] ListPorts()
    {
        var names = SerialPort.GetPortNames();
        Array.Sort(names, (a, b) => PortNumber(a).CompareTo(PortNumber(b)));
        return names;
    }

    private static int PortNumber(string name)
    {
        var digits = new string(name.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out var n) ? n : int.MaxValue;
    }

    public void Open(string portName)
    {
        Close();
        lock (_rx)
        {
            _rx.Clear();
        }

        var port = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One)
        {
            DtrEnable = true,
            Encoding = Encoding.UTF8,
            NewLine = "\n",
            ReadTimeout = 500,
            WriteTimeout = 500,
        };
        port.DataReceived += OnDataReceived;
        port.Open();
        _port = port;
    }

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        List<string>? lines = null;
        try
        {
            var port = (SerialPort)sender;
            var chunk = port.ReadExisting();
            if (chunk.Length == 0)
            {
                return;
            }

            lock (_rx)
            {
                _rx.Append(chunk);
                int idx;
                while ((idx = IndexOfNewline(_rx)) >= 0)
                {
                    var line = _rx.ToString(0, idx).TrimEnd('\r');
                    _rx.Remove(0, idx + 1);
                    if (line.Length > 0)
                    {
                        (lines ??= new List<string>()).Add(line);
                    }
                }

                if (_rx.Length > 4096)
                {
                    _rx.Clear(); // lixo sem fim de linha: descarta para não crescer sem limite
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Error?.Invoke("Falha de leitura da porta: " + ex.Message);
            return;
        }

        if (lines != null)
        {
            foreach (var line in lines)
            {
                LineReceived?.Invoke(line);
            }
        }
    }

    private static int IndexOfNewline(StringBuilder sb)
    {
        for (var i = 0; i < sb.Length; i++)
        {
            if (sb[i] == '\n')
            {
                return i;
            }
        }

        return -1;
    }

    public void SendLine(string line)
    {
        var port = _port ?? throw new InvalidOperationException("Porta fechada.");
        try
        {
            lock (_writeLock)
            {
                port.Write(line + "\n");
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException or UnauthorizedAccessException)
        {
            Error?.Invoke("Falha de escrita na porta: " + ex.Message);
            throw;
        }
    }

    public void Close()
    {
        var port = _port;
        _port = null;
        if (port == null)
        {
            return;
        }

        port.DataReceived -= OnDataReceived;
        try
        {
            if (port.IsOpen)
            {
                port.Close();
            }
        }
        catch (Exception)
        {
            // porta já removida: nada a fazer
        }

        port.Dispose();
    }

    public void Dispose() => Close();
}
