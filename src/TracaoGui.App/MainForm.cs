using System.Text;
using TracaoGui.Core;

namespace TracaoGui.App;

/// <summary>
/// Tela única da IHM de bancada. Toda a lógica de protocolo está em TracaoGui.Core; aqui só há apresentação.
/// Os eventos da sessão chegam em thread secundária e são repassados à thread da tela por <see cref="RunOnUi"/>.
/// </summary>
public partial class MainForm : Form
{
    private const int MaxLogChars = 200_000;

    private readonly PicoSession _session;
    private bool _jogButtonDown;

    public MainForm()
    {
        InitializeComponent();

        _session = new PicoSession(new SerialPicoLink());
        _session.LineReceived += line => RunOnUi(() => AppendLog("<< " + line));
        _session.LineSent += line => RunOnUi(() => AppendLog(">> " + line));
        _session.LinkError += text => RunOnUi(() => OnLinkError(text));
        _session.MessageReceived += message => RunOnUi(() => OnMessage(message));

        UpdateConnectionUi();
    }

    // ------------------------------------------------------------------ ciclo de vida da janela

    private void MainForm_Load(object sender, EventArgs e)
    {
        if (DesignMode)
        {
            return; // no editor visual não abre porta nem inicia temporizador
        }

        RefreshPorts();
        tmrUi.Start();
    }

    private void MainForm_Deactivate(object sender, EventArgs e)
    {
        // Perdeu o foco (Alt+Tab, outra janela): nunca deixar um jog correndo sem ninguém olhando.
        StopJogNow();
    }

    private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
    {
        tmrUi.Stop();
        try
        {
            _session.StopJogIfActive();
            _session.Disconnect();
        }
        catch (Exception)
        {
            // fechando de qualquer jeito
        }
    }

    private void MainForm_FormClosed(object sender, FormClosedEventArgs e)
    {
        _session.Dispose();
    }

    // ------------------------------------------------------------------ conexão

    private void RefreshPorts()
    {
        var previous = cmbPorts.SelectedItem as string;
        var ports = SerialPicoLink.ListPorts();

        cmbPorts.BeginUpdate();
        cmbPorts.Items.Clear();
        foreach (var port in ports)
        {
            cmbPorts.Items.Add(port);
        }

        cmbPorts.EndUpdate();

        if (previous != null && cmbPorts.Items.Contains(previous))
        {
            cmbPorts.SelectedItem = previous;
        }
        else if (cmbPorts.Items.Contains("COM10"))
        {
            cmbPorts.SelectedItem = "COM10";
        }
        else if (cmbPorts.Items.Count > 0)
        {
            cmbPorts.SelectedIndex = 0;
        }
    }

    private void btnRefresh_Click(object sender, EventArgs e)
    {
        RefreshPorts();
    }

    private void btnConnect_Click(object sender, EventArgs e)
    {
        if (_session.IsConnected)
        {
            StopJogNow();
            _session.Disconnect();
            AppendLog("-- desconectado");
            UpdateConnectionUi();
            return;
        }

        if (cmbPorts.SelectedItem is not string port)
        {
            MessageBox.Show(this, "Selecione uma porta.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            _session.Connect(port);
            AppendLog("-- conectado em " + port);
            _session.Send(PicoCommands.Status); // pede o "st" para preencher fase, posição, garras
        }
        catch (Exception ex)
        {
            AppendLog("-- falha ao abrir " + port + ": " + ex.Message);
            MessageBox.Show(
                this,
                "Não foi possível abrir " + port + ".\n\n" + ex.Message +
                "\n\nVerifique se outro programa (monitor serial do VS Code, PuTTY, Arduino IDE) está usando a porta.",
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        UpdateConnectionUi();
    }

    private void OnLinkError(string text)
    {
        AppendLog("-- erro de porta: " + text);
        if (!_session.IsConnected)
        {
            UpdateConnectionUi();
        }
    }

    private void UpdateConnectionUi()
    {
        var connected = _session.IsConnected;
        btnConnect.Text = connected ? "Desconectar" : "Conectar";
        cmbPorts.Enabled = !connected;
        btnRefresh.Enabled = !connected;

        grpCommands.Enabled = connected;
        grpMotion.Enabled = connected;
        btnStop.Enabled = connected;

        if (!connected)
        {
            lblLink.Text = "Desconectado";
            lblLink.ForeColor = Color.Gray;
        }

        ApplyMotionGate();
    }

    // ------------------------------------------------------------------ comandos

    private bool SendCommand(string line)
    {
        if (!_session.Send(line))
        {
            AppendLog("-- não enviado (porta fechada ou erro): " + line);
            UpdateConnectionUi();
            return false;
        }

        return true;
    }

    private void btnStatus_Click(object sender, EventArgs e) => SendCommand(PicoCommands.Status);

    private void btnInputs_Click(object sender, EventArgs e) => SendCommand(PicoCommands.Inputs);

    private void btnAck_Click(object sender, EventArgs e) => SendCommand(PicoCommands.Ack);

    private void btnAbort_Click(object sender, EventArgs e) => SendCommand(PicoCommands.Abort);

    private void btnRef_Click(object sender, EventArgs e) => SendCommand(PicoCommands.Reference);

    private void btnGoto_Click(object sender, EventArgs e) => SendCommand(PicoCommands.GotoGap);

    private void btnClamp_Click(object sender, EventArgs e) => SendCommand(PicoCommands.Clamp);

    private void btnTest_Click(object sender, EventArgs e) => SendCommand(PicoCommands.Test);

    private void btnReturn_Click(object sender, EventArgs e) => SendCommand(PicoCommands.Return);

    private void btnOpen_Click(object sender, EventArgs e) => SendCommand(PicoCommands.OpenGrips);

    private void btnGap_Click(object sender, EventArgs e)
    {
        if (SendCommand(PicoCommands.SetGap((int)nudGap.Value)))
        {
            SendCommand(PicoCommands.Status); // confirma o valor que a Pico guardou
        }
    }

    private void btnSend_Click(object sender, EventArgs e) => SendRawText();

    private void txtRaw_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            SendRawText();
        }
    }

    private void SendRawText()
    {
        var text = txtRaw.Text.Trim();
        if (text.Length == 0)
        {
            return;
        }

        if (PicoCommands.IsMotionCommand(text) && !chkMotion.Checked)
        {
            AppendLog("-- bloqueado: \"" + text + "\" move a máquina; marque \"Habilitar movimento\" primeiro.");
            return;
        }

        if (SendCommand(text))
        {
            txtRaw.Clear();
        }
    }

    private void btnStop_Click(object sender, EventArgs e)
    {
        _jogButtonDown = false;
        if (!_session.SendStop())
        {
            AppendLog("-- ATENÇÃO: o comando de parada pode não ter chegado à Pico. Use a parada de emergência física.");
        }
    }

    private void btnClearLog_Click(object sender, EventArgs e)
    {
        txtLog.Clear();
    }

    // ------------------------------------------------------------------ movimento / jog

    private void chkMotion_CheckedChanged(object sender, EventArgs e)
    {
        if (!chkMotion.Checked)
        {
            StopJogNow();
        }

        ApplyMotionGate();
    }

    /// <summary>Botões que movem a máquina só ficam ativos com a caixa "Habilitar movimento" marcada.</summary>
    private void ApplyMotionGate()
    {
        var allowed = _session.IsConnected && chkMotion.Checked;
        btnRef.Enabled = allowed;
        btnGoto.Enabled = allowed;
        btnClamp.Enabled = allowed;
        btnTest.Enabled = allowed;
        btnReturn.Enabled = allowed;
        btnOpen.Enabled = allowed;
        btnJogMinus.Enabled = allowed;
        btnJogPlus.Enabled = allowed;
        nudJogSpeed.Enabled = allowed;
    }

    private void StartJog(JogDirection direction)
    {
        if (!chkMotion.Checked)
        {
            return;
        }

        _jogButtonDown = true;
        if (!_session.StartJog(direction, (int)nudJogSpeed.Value))
        {
            _jogButtonDown = false;
            AppendLog("-- jog não enviado.");
        }
    }

    /// <summary>Envia "jog 0" se houver jog em andamento. Seguro de chamar várias vezes.</summary>
    private void StopJogNow()
    {
        _jogButtonDown = false;
        try
        {
            _session.StopJogIfActive();
        }
        catch (Exception ex)
        {
            AppendLog("-- erro ao parar jog: " + ex.Message);
        }
    }

    private void btnJogMinus_MouseDown(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            StartJog(JogDirection.Minus);
        }
    }

    private void btnJogMinus_MouseUp(object sender, MouseEventArgs e) => StopJogNow();

    private void btnJogMinus_MouseCaptureChanged(object sender, EventArgs e)
    {
        if (_jogButtonDown && !btnJogMinus.Capture)
        {
            StopJogNow();
        }
    }

    private void btnJogPlus_MouseDown(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            StartJog(JogDirection.Plus);
        }
    }

    private void btnJogPlus_MouseUp(object sender, MouseEventArgs e) => StopJogNow();

    private void btnJogPlus_MouseCaptureChanged(object sender, EventArgs e)
    {
        if (_jogButtonDown && !btnJogPlus.Capture)
        {
            StopJogNow();
        }
    }

    // ------------------------------------------------------------------ mensagens da Pico

    private void OnMessage(PicoMessage message)
    {
        switch (message)
        {
            case FaultMessage fault:
                AppendLog("** FALHA: " + fault.Name);
                break;
            case TestResultMessage result:
                AppendLog(string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    "** Ensaio concluído ({0}): Fmax {1:0.0} N ({2:0.00} kgf) a {3:0.00} mm; curso {4:0.00} mm",
                    result.End,
                    result.FmaxN,
                    result.FmaxKgf,
                    result.PositionAtFmaxMm,
                    result.TravelMm));
                break;
            case JogRefusedMessage refused:
                AppendLog("** jog recusado: " + refused.Reason);
                break;
        }

        RefreshTelemetry();
    }

    private void tmrUi_Tick(object sender, EventArgs e)
    {
        if (!_session.IsConnected)
        {
            if (btnConnect.Text != "Conectar")
            {
                UpdateConnectionUi(); // a porta caiu (cabo removido)
            }

            return;
        }

        // Sem dados da Pico e com jog em andamento: parar o que for possível.
        if (_session.IsStale && _session.JogActive)
        {
            AppendLog("-- sem telemetria durante jog: enviando jog 0");
            StopJogNow();
        }

        RefreshTelemetry();
    }

    private void RefreshTelemetry()
    {
        var s = _session.Snapshot;

        if (!_session.IsConnected)
        {
            return;
        }

        var stale = _session.IsStale;
        lblLink.Text = stale ? "SEM DADOS DA PICO" : "Conectado";
        lblLink.ForeColor = stale ? Color.Firebrick : Color.ForestGreen;

        var failed = s.State == (int)MachineStateCode.Falha;
        lblState.Text = s.State is int code ? MachineStateNames.Name(code) : "—";
        lblState.ForeColor = failed ? Color.Firebrick : SystemColors.ControlText;

        lblForce.Text = s.ForceKgf is double kgf ? kgf.ToString("0.000") + " kgf" : "— kgf";
        lblForceN.Text = s.ForceN is double n ? n.ToString("0.00") + " N" : "— N (célula sem calibração?)";
        lblRaw.Text = "Contagem bruta: " + (s.RawCounts?.ToString() ?? "—");
        lblHx.Text = "HX711: " + (s.Hx711Status is int hx ? Hx711StatusNames.Name(hx) : "—");

        var age = _session.TelemetryAge;
        lblAge.Text = "Último dado: " + (age is TimeSpan a ? a.TotalSeconds.ToString("0.0") + " s atrás" : "—");

        lblPos.Text = "Posição: " + (s.PositionMm is double p ? p.ToString("0.00") + " mm do zero" : "— (envie st)");
        lblPhase.Text = "Fase: " + (s.Phase ?? "—");
        lblRef.Text = "Referência: " + (s.Referenced is bool r ? (r ? "feita" : "NÃO referenciado") : "—");
        lblGap.Text = "Abertura de ensaio: " + (s.GapMm is int g ? g + " mm" : "—");
        lblGrips.Text = "Garras: " + (s.GripsClosed is bool c ? (c ? "fechadas" : "abertas") : "—");
    }

    // ------------------------------------------------------------------ utilitários

    /// <summary>Executa na thread da tela (a sessão dispara eventos na thread da porta serial).</summary>
    private void RunOnUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }

        try
        {
            if (InvokeRequired)
            {
                BeginInvoke(action);
            }
            else
            {
                action();
            }
        }
        catch (ObjectDisposedException)
        {
            // janela fechando
        }
        catch (InvalidOperationException)
        {
            // handle destruído entre a checagem e a chamada
        }
    }

    private void AppendLog(string text)
    {
        if (txtLog.TextLength > MaxLogChars)
        {
            txtLog.Select(0, MaxLogChars / 2);
            txtLog.SelectedText = string.Empty;
        }

        var sb = new StringBuilder();
        sb.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append("  ").Append(text).Append(Environment.NewLine);
        txtLog.AppendText(sb.ToString());
    }
}
