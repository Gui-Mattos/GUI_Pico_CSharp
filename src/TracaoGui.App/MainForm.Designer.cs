#nullable disable
namespace TracaoGui.App
{
    partial class MainForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            panelTop = new Panel();
            lblPort = new Label();
            cmbPorts = new ComboBox();
            btnRefresh = new Button();
            btnConnect = new Button();
            lblLink = new Label();
            btnClearLog = new Button();
            grpState = new GroupBox();
            lblStateCaption = new Label();
            lblState = new Label();
            lblForceCaption = new Label();
            lblForce = new Label();
            lblForceN = new Label();
            lblRaw = new Label();
            lblHx = new Label();
            lblAge = new Label();
            lblPos = new Label();
            lblPhase = new Label();
            lblRef = new Label();
            lblGap = new Label();
            lblGrips = new Label();
            grpCommands = new GroupBox();
            btnStatus = new Button();
            btnInputs = new Button();
            btnAck = new Button();
            btnAbort = new Button();
            btnRef = new Button();
            btnGoto = new Button();
            btnClamp = new Button();
            btnTest = new Button();
            btnReturn = new Button();
            btnOpen = new Button();
            lblGapCaption = new Label();
            nudGap = new NumericUpDown();
            btnGap = new Button();
            txtRaw = new TextBox();
            btnSend = new Button();
            grpMotion = new GroupBox();
            chkMotion = new CheckBox();
            lblJogCaption = new Label();
            nudJogSpeed = new NumericUpDown();
            btnJogMinus = new Button();
            btnJogPlus = new Button();
            btnStop = new Button();
            txtLog = new TextBox();
            tmrUi = new System.Windows.Forms.Timer(components);
            panelTop.SuspendLayout();
            grpState.SuspendLayout();
            grpCommands.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)nudGap).BeginInit();
            grpMotion.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)nudJogSpeed).BeginInit();
            SuspendLayout();
            // 
            // panelTop
            // 
            panelTop.Controls.Add(lblPort);
            panelTop.Controls.Add(cmbPorts);
            panelTop.Controls.Add(btnRefresh);
            panelTop.Controls.Add(btnConnect);
            panelTop.Controls.Add(lblLink);
            panelTop.Dock = DockStyle.Top;
            panelTop.Location = new Point(0, 0);
            panelTop.Name = "panelTop";
            panelTop.Size = new Size(992, 48);
            panelTop.TabIndex = 0;
            // 
            // lblPort
            // 
            lblPort.AutoSize = true;
            lblPort.Location = new Point(12, 17);
            lblPort.Name = "lblPort";
            lblPort.Size = new Size(38, 15);
            lblPort.TabIndex = 0;
            lblPort.Text = "Porta:";
            // 
            // cmbPorts
            // 
            cmbPorts.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbPorts.FormattingEnabled = true;
            cmbPorts.Location = new Point(60, 13);
            cmbPorts.Name = "cmbPorts";
            cmbPorts.Size = new Size(130, 23);
            cmbPorts.TabIndex = 0;
            // 
            // btnRefresh
            // 
            btnRefresh.Location = new Point(200, 11);
            btnRefresh.Name = "btnRefresh";
            btnRefresh.Size = new Size(90, 28);
            btnRefresh.TabIndex = 1;
            btnRefresh.Text = "Atualizar";
            btnRefresh.UseVisualStyleBackColor = true;
            btnRefresh.Click += btnRefresh_Click;
            // 
            // btnConnect
            // 
            btnConnect.Location = new Point(300, 11);
            btnConnect.Name = "btnConnect";
            btnConnect.Size = new Size(110, 28);
            btnConnect.TabIndex = 2;
            btnConnect.Text = "Conectar";
            btnConnect.UseVisualStyleBackColor = true;
            btnConnect.Click += btnConnect_Click;
            // 
            // lblLink
            // 
            lblLink.AutoSize = true;
            lblLink.Font = new Font("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point, 0);
            lblLink.ForeColor = Color.Gray;
            lblLink.Location = new Point(424, 16);
            lblLink.Name = "lblLink";
            lblLink.Size = new Size(103, 19);
            lblLink.TabIndex = 3;
            lblLink.Text = "Desconectado";
            // 
            // btnClearLog
            // 
            btnClearLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClearLog.Location = new Point(880, 657);
            btnClearLog.Name = "btnClearLog";
            btnClearLog.Size = new Size(100, 28);
            btnClearLog.TabIndex = 3;
            btnClearLog.Text = "Limpar log";
            btnClearLog.UseVisualStyleBackColor = true;
            btnClearLog.Click += btnClearLog_Click;
            // 
            // grpState
            // 
            grpState.Controls.Add(lblStateCaption);
            grpState.Controls.Add(lblState);
            grpState.Controls.Add(lblForceCaption);
            grpState.Controls.Add(lblForce);
            grpState.Controls.Add(lblForceN);
            grpState.Controls.Add(lblRaw);
            grpState.Controls.Add(lblHx);
            grpState.Controls.Add(lblAge);
            grpState.Controls.Add(lblPos);
            grpState.Controls.Add(lblPhase);
            grpState.Controls.Add(lblRef);
            grpState.Controls.Add(lblGap);
            grpState.Controls.Add(lblGrips);
            grpState.Location = new Point(12, 58);
            grpState.Name = "grpState";
            grpState.Size = new Size(480, 200);
            grpState.TabIndex = 4;
            grpState.TabStop = false;
            grpState.Text = "Telemetria";
            // 
            // lblStateCaption
            // 
            lblStateCaption.AutoSize = true;
            lblStateCaption.Location = new Point(12, 24);
            lblStateCaption.Name = "lblStateCaption";
            lblStateCaption.Size = new Size(42, 15);
            lblStateCaption.TabIndex = 0;
            lblStateCaption.Text = "Estado";
            // 
            // lblState
            // 
            lblState.AutoSize = true;
            lblState.Font = new Font("Segoe UI", 18F, FontStyle.Bold, GraphicsUnit.Point, 0);
            lblState.Location = new Point(12, 42);
            lblState.Name = "lblState";
            lblState.Size = new Size(38, 32);
            lblState.TabIndex = 1;
            lblState.Text = "—";
            // 
            // lblForceCaption
            // 
            lblForceCaption.AutoSize = true;
            lblForceCaption.Location = new Point(250, 24);
            lblForceCaption.Name = "lblForceCaption";
            lblForceCaption.Size = new Size(36, 15);
            lblForceCaption.TabIndex = 2;
            lblForceCaption.Text = "Força";
            // 
            // lblForce
            // 
            lblForce.AutoSize = true;
            lblForce.Font = new Font("Segoe UI", 18F, FontStyle.Bold, GraphicsUnit.Point, 0);
            lblForce.Location = new Point(250, 42);
            lblForce.Name = "lblForce";
            lblForce.Size = new Size(82, 32);
            lblForce.TabIndex = 3;
            lblForce.Text = "— kgf";
            // 
            // lblForceN
            // 
            lblForceN.AutoSize = true;
            lblForceN.Location = new Point(250, 84);
            lblForceN.Name = "lblForceN";
            lblForceN.Size = new Size(31, 15);
            lblForceN.TabIndex = 4;
            lblForceN.Text = "— N";
            // 
            // lblRaw
            // 
            lblRaw.AutoSize = true;
            lblRaw.Location = new Point(12, 100);
            lblRaw.Name = "lblRaw";
            lblRaw.Size = new Size(112, 15);
            lblRaw.TabIndex = 5;
            lblRaw.Text = "Contagem bruta: —";
            // 
            // lblHx
            // 
            lblHx.AutoSize = true;
            lblHx.Location = new Point(12, 124);
            lblHx.Name = "lblHx";
            lblHx.Size = new Size(59, 15);
            lblHx.TabIndex = 6;
            lblHx.Text = "HX711: —";
            // 
            // lblAge
            // 
            lblAge.AutoSize = true;
            lblAge.Location = new Point(12, 148);
            lblAge.Name = "lblAge";
            lblAge.Size = new Size(91, 15);
            lblAge.TabIndex = 7;
            lblAge.Text = "Último dado: —";
            // 
            // lblPos
            // 
            lblPos.AutoSize = true;
            lblPos.Location = new Point(12, 172);
            lblPos.Name = "lblPos";
            lblPos.Size = new Size(66, 15);
            lblPos.TabIndex = 8;
            lblPos.Text = "Posição: —";
            // 
            // lblPhase
            // 
            lblPhase.AutoSize = true;
            lblPhase.Location = new Point(250, 108);
            lblPhase.Name = "lblPhase";
            lblPhase.Size = new Size(48, 15);
            lblPhase.TabIndex = 9;
            lblPhase.Text = "Fase: —";
            // 
            // lblRef
            // 
            lblRef.AutoSize = true;
            lblRef.Location = new Point(250, 132);
            lblRef.Name = "lblRef";
            lblRef.Size = new Size(80, 15);
            lblRef.TabIndex = 10;
            lblRef.Text = "Referência: —";
            // 
            // lblGap
            // 
            lblGap.AutoSize = true;
            lblGap.Location = new Point(250, 156);
            lblGap.Name = "lblGap";
            lblGap.Size = new Size(124, 15);
            lblGap.TabIndex = 11;
            lblGap.Text = "Abertura de ensaio: —";
            // 
            // lblGrips
            // 
            lblGrips.AutoSize = true;
            lblGrips.Location = new Point(250, 180);
            lblGrips.Name = "lblGrips";
            lblGrips.Size = new Size(58, 15);
            lblGrips.TabIndex = 12;
            lblGrips.Text = "Garras: —";
            // 
            // grpCommands
            // 
            grpCommands.Controls.Add(btnStatus);
            grpCommands.Controls.Add(btnInputs);
            grpCommands.Controls.Add(btnAck);
            grpCommands.Controls.Add(btnAbort);
            grpCommands.Controls.Add(btnRef);
            grpCommands.Controls.Add(btnGoto);
            grpCommands.Controls.Add(btnClamp);
            grpCommands.Controls.Add(btnTest);
            grpCommands.Controls.Add(btnReturn);
            grpCommands.Controls.Add(btnOpen);
            grpCommands.Controls.Add(lblGapCaption);
            grpCommands.Controls.Add(nudGap);
            grpCommands.Controls.Add(btnGap);
            grpCommands.Controls.Add(txtRaw);
            grpCommands.Controls.Add(btnSend);
            grpCommands.Location = new Point(500, 58);
            grpCommands.Name = "grpCommands";
            grpCommands.Size = new Size(480, 200);
            grpCommands.TabIndex = 5;
            grpCommands.TabStop = false;
            grpCommands.Text = "Comandos";
            // 
            // btnStatus
            // 
            btnStatus.Location = new Point(10, 22);
            btnStatus.Name = "btnStatus";
            btnStatus.Size = new Size(108, 30);
            btnStatus.TabIndex = 6;
            btnStatus.Text = "Estado (st)";
            btnStatus.UseVisualStyleBackColor = true;
            btnStatus.Click += btnStatus_Click;
            // 
            // btnInputs
            // 
            btnInputs.Location = new Point(126, 22);
            btnInputs.Name = "btnInputs";
            btnInputs.Size = new Size(108, 30);
            btnInputs.TabIndex = 7;
            btnInputs.Text = "Entradas (in)";
            btnInputs.UseVisualStyleBackColor = true;
            btnInputs.Click += btnInputs_Click;
            // 
            // btnAck
            // 
            btnAck.Location = new Point(242, 22);
            btnAck.Name = "btnAck";
            btnAck.Size = new Size(108, 30);
            btnAck.TabIndex = 8;
            btnAck.Text = "Reconhecer falha";
            btnAck.UseVisualStyleBackColor = true;
            btnAck.Click += btnAck_Click;
            // 
            // btnAbort
            // 
            btnAbort.Location = new Point(358, 22);
            btnAbort.Name = "btnAbort";
            btnAbort.Size = new Size(108, 30);
            btnAbort.TabIndex = 9;
            btnAbort.Text = "Abortar";
            btnAbort.UseVisualStyleBackColor = true;
            btnAbort.Click += btnAbort_Click;
            // 
            // btnRef
            // 
            btnRef.Location = new Point(10, 58);
            btnRef.Name = "btnRef";
            btnRef.Size = new Size(108, 30);
            btnRef.TabIndex = 10;
            btnRef.Text = "Referenciar";
            btnRef.UseVisualStyleBackColor = true;
            btnRef.Click += btnRef_Click;
            // 
            // btnGoto
            // 
            btnGoto.Location = new Point(126, 58);
            btnGoto.Name = "btnGoto";
            btnGoto.Size = new Size(108, 30);
            btnGoto.TabIndex = 11;
            btnGoto.Text = "Ir à abertura";
            btnGoto.UseVisualStyleBackColor = true;
            btnGoto.Click += btnGoto_Click;
            // 
            // btnClamp
            // 
            btnClamp.Location = new Point(242, 58);
            btnClamp.Name = "btnClamp";
            btnClamp.Size = new Size(108, 30);
            btnClamp.TabIndex = 12;
            btnClamp.Text = "Fixar";
            btnClamp.UseVisualStyleBackColor = true;
            btnClamp.Click += btnClamp_Click;
            // 
            // btnTest
            // 
            btnTest.Location = new Point(358, 58);
            btnTest.Name = "btnTest";
            btnTest.Size = new Size(108, 30);
            btnTest.TabIndex = 13;
            btnTest.Text = "Ensaiar";
            btnTest.UseVisualStyleBackColor = true;
            btnTest.Click += btnTest_Click;
            // 
            // btnReturn
            // 
            btnReturn.Location = new Point(10, 94);
            btnReturn.Name = "btnReturn";
            btnReturn.Size = new Size(108, 30);
            btnReturn.TabIndex = 14;
            btnReturn.Text = "Retornar";
            btnReturn.UseVisualStyleBackColor = true;
            btnReturn.Click += btnReturn_Click;
            // 
            // btnOpen
            // 
            btnOpen.Location = new Point(126, 94);
            btnOpen.Name = "btnOpen";
            btnOpen.Size = new Size(108, 30);
            btnOpen.TabIndex = 15;
            btnOpen.Text = "Abrir garras";
            btnOpen.UseVisualStyleBackColor = true;
            btnOpen.Click += btnOpen_Click;
            // 
            // lblGapCaption
            // 
            lblGapCaption.AutoSize = true;
            lblGapCaption.Location = new Point(10, 138);
            lblGapCaption.Name = "lblGapCaption";
            lblGapCaption.Size = new Size(89, 15);
            lblGapCaption.TabIndex = 16;
            lblGapCaption.Text = "Abertura (mm):";
            // 
            // nudGap
            // 
            nudGap.Location = new Point(110, 134);
            nudGap.Maximum = new decimal(new int[] { 250, 0, 0, 0 });
            nudGap.Minimum = new decimal(new int[] { 40, 0, 0, 0 });
            nudGap.Name = "nudGap";
            nudGap.Size = new Size(64, 23);
            nudGap.TabIndex = 16;
            nudGap.Value = new decimal(new int[] { 100, 0, 0, 0 });
            // 
            // btnGap
            // 
            btnGap.Location = new Point(184, 132);
            btnGap.Name = "btnGap";
            btnGap.Size = new Size(108, 28);
            btnGap.TabIndex = 17;
            btnGap.Text = "Definir (gap)";
            btnGap.UseVisualStyleBackColor = true;
            btnGap.Click += btnGap_Click;
            // 
            // txtRaw
            // 
            txtRaw.Location = new Point(10, 166);
            txtRaw.Name = "txtRaw";
            txtRaw.Size = new Size(340, 23);
            txtRaw.TabIndex = 18;
            txtRaw.KeyDown += txtRaw_KeyDown;
            // 
            // btnSend
            // 
            btnSend.Location = new Point(358, 164);
            btnSend.Name = "btnSend";
            btnSend.Size = new Size(108, 28);
            btnSend.TabIndex = 19;
            btnSend.Text = "Enviar texto";
            btnSend.UseVisualStyleBackColor = true;
            btnSend.Click += btnSend_Click;
            // 
            // grpMotion
            // 
            grpMotion.Controls.Add(chkMotion);
            grpMotion.Controls.Add(lblJogCaption);
            grpMotion.Controls.Add(nudJogSpeed);
            grpMotion.Controls.Add(btnJogMinus);
            grpMotion.Controls.Add(btnJogPlus);
            grpMotion.Location = new Point(12, 268);
            grpMotion.Name = "grpMotion";
            grpMotion.Size = new Size(968, 151);
            grpMotion.TabIndex = 20;
            grpMotion.TabStop = false;
            grpMotion.Text = "Movimento";
            // 
            // chkMotion
            // 
            chkMotion.AutoSize = true;
            chkMotion.Location = new Point(12, 24);
            chkMotion.Name = "chkMotion";
            chkMotion.Size = new Size(136, 19);
            chkMotion.TabIndex = 21;
            chkMotion.Text = "Habilitar movimento";
            chkMotion.UseVisualStyleBackColor = true;
            chkMotion.CheckedChanged += chkMotion_CheckedChanged;
            // 
            // lblJogCaption
            // 
            lblJogCaption.AutoSize = true;
            lblJogCaption.Location = new Point(12, 54);
            lblJogCaption.Name = "lblJogCaption";
            lblJogCaption.Size = new Size(155, 15);
            lblJogCaption.TabIndex = 22;
            lblJogCaption.Text = "Jog - velocidade (mm/min):";
            // 
            // nudJogSpeed
            // 
            nudJogSpeed.Location = new Point(190, 50);
            nudJogSpeed.Maximum = new decimal(new int[] { 300, 0, 0, 0 });
            nudJogSpeed.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            nudJogSpeed.Name = "nudJogSpeed";
            nudJogSpeed.Size = new Size(70, 23);
            nudJogSpeed.TabIndex = 22;
            nudJogSpeed.Value = new decimal(new int[] { 20, 0, 0, 0 });
            // 
            // btnJogMinus
            // 
            btnJogMinus.Location = new Point(648, 23);
            btnJogMinus.Name = "btnJogMinus";
            btnJogMinus.Size = new Size(150, 50);
            btnJogMinus.TabIndex = 23;
            btnJogMinus.Text = "Jog -";
            btnJogMinus.UseVisualStyleBackColor = true;
            btnJogMinus.MouseCaptureChanged += btnJogMinus_MouseCaptureChanged;
            btnJogMinus.MouseDown += btnJogMinus_MouseDown;
            btnJogMinus.MouseUp += btnJogMinus_MouseUp;
            // 
            // btnJogPlus
            // 
            btnJogPlus.Location = new Point(804, 22);
            btnJogPlus.Name = "btnJogPlus";
            btnJogPlus.Size = new Size(150, 50);
            btnJogPlus.TabIndex = 24;
            btnJogPlus.Text = "Jog +";
            btnJogPlus.UseVisualStyleBackColor = true;
            btnJogPlus.MouseCaptureChanged += btnJogPlus_MouseCaptureChanged;
            btnJogPlus.MouseDown += btnJogPlus_MouseDown;
            btnJogPlus.MouseUp += btnJogPlus_MouseUp;
            // 
            // btnStop
            // 
            btnStop.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnStop.BackColor = Color.Firebrick;
            btnStop.Font = new Font("Segoe UI", 14F, FontStyle.Bold, GraphicsUnit.Point, 0);
            btnStop.ForeColor = Color.White;
            btnStop.Location = new Point(654, 358);
            btnStop.Name = "btnStop";
            btnStop.Size = new Size(326, 44);
            btnStop.TabIndex = 25;
            btnStop.Text = "PARAR ";
            btnStop.UseVisualStyleBackColor = false;
            btnStop.Click += btnStop_Click;
            // 
            // txtLog
            // 
            txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtLog.BackColor = Color.White;
            txtLog.Font = new Font("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point, 0);
            txtLog.Location = new Point(12, 425);
            txtLog.Multiline = true;
            txtLog.Name = "txtLog";
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Size = new Size(968, 226);
            txtLog.TabIndex = 26;
            // 
            // tmrUi
            // 
            tmrUi.Interval = 250;
            tmrUi.Tick += tmrUi_Tick;
            // 
            // MainForm
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(992, 690);
            Controls.Add(btnStop);
            Controls.Add(panelTop);
            Controls.Add(grpState);
            Controls.Add(grpCommands);
            Controls.Add(grpMotion);
            Controls.Add(btnClearLog);
            Controls.Add(txtLog);
            MinimumSize = new Size(1008, 600);
            Name = "MainForm";
            StartPosition = FormStartPosition.CenterScreen;
            Text = "Tração - IHM de bancada (Pico 2)";
            Deactivate += MainForm_Deactivate;
            FormClosing += MainForm_FormClosing;
            FormClosed += MainForm_FormClosed;
            Load += MainForm_Load;
            panelTop.ResumeLayout(false);
            panelTop.PerformLayout();
            grpState.ResumeLayout(false);
            grpState.PerformLayout();
            grpCommands.ResumeLayout(false);
            grpCommands.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)nudGap).EndInit();
            grpMotion.ResumeLayout(false);
            grpMotion.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)nudJogSpeed).EndInit();
            ResumeLayout(false);
            PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Panel panelTop;
        private System.Windows.Forms.Label lblPort;
        private System.Windows.Forms.ComboBox cmbPorts;
        private System.Windows.Forms.Button btnRefresh;
        private System.Windows.Forms.Button btnConnect;
        private System.Windows.Forms.Label lblLink;
        private System.Windows.Forms.Button btnClearLog;
        private System.Windows.Forms.GroupBox grpState;
        private System.Windows.Forms.Label lblStateCaption;
        private System.Windows.Forms.Label lblState;
        private System.Windows.Forms.Label lblForceCaption;
        private System.Windows.Forms.Label lblForce;
        private System.Windows.Forms.Label lblForceN;
        private System.Windows.Forms.Label lblRaw;
        private System.Windows.Forms.Label lblHx;
        private System.Windows.Forms.Label lblAge;
        private System.Windows.Forms.Label lblPos;
        private System.Windows.Forms.Label lblPhase;
        private System.Windows.Forms.Label lblRef;
        private System.Windows.Forms.Label lblGap;
        private System.Windows.Forms.Label lblGrips;
        private System.Windows.Forms.GroupBox grpCommands;
        private System.Windows.Forms.Button btnStatus;
        private System.Windows.Forms.Button btnInputs;
        private System.Windows.Forms.Button btnAck;
        private System.Windows.Forms.Button btnAbort;
        private System.Windows.Forms.Button btnRef;
        private System.Windows.Forms.Button btnGoto;
        private System.Windows.Forms.Button btnClamp;
        private System.Windows.Forms.Button btnTest;
        private System.Windows.Forms.Button btnReturn;
        private System.Windows.Forms.Button btnOpen;
        private System.Windows.Forms.Label lblGapCaption;
        private System.Windows.Forms.NumericUpDown nudGap;
        private System.Windows.Forms.Button btnGap;
        private System.Windows.Forms.TextBox txtRaw;
        private System.Windows.Forms.Button btnSend;
        private System.Windows.Forms.GroupBox grpMotion;
        private System.Windows.Forms.CheckBox chkMotion;
        private System.Windows.Forms.Label lblJogCaption;
        private System.Windows.Forms.NumericUpDown nudJogSpeed;
        private System.Windows.Forms.Button btnJogMinus;
        private System.Windows.Forms.Button btnJogPlus;
        private System.Windows.Forms.Button btnStop;
        private System.Windows.Forms.TextBox txtLog;
        private System.Windows.Forms.Timer tmrUi;
    }
}
