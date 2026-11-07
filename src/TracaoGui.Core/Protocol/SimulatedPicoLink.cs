using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace TracaoGui.Core.Protocol;

/// <summary>
/// Simulador da Pico 2 que fala o protocolo JSON v1, para desenvolver e demonstrar a GUI sem a máquina.
/// Reproduz, de forma simplificada, a máquina de estados do firmware (machine_fsm.c), o sequenciador (referência,
/// reposicionamento, fixar, ensaiar, retornar, jog com homem-morto) e uma curva de tração de papel com ruptura.
/// NÃO substitui os testes do firmware: as regras reais ficam na Pico.
/// </summary>
public sealed class SimulatedPicoLink : IPicoLink
{
    public const string PortName = "SIMULADOR";

    private const double RefOpenMm = 300;
    private const double FastMmMin = 300;
    private const double TestMmMin = 20;
    private const double JogTimeoutS = 0.5;
    private const double SamplePeriodS = 1.0 / 80;
    private const double StatusPeriodS = 0.1;

    private readonly object _lock = new();
    private readonly Random _rng;
    private Thread? _thread;
    private volatile bool _run;

    // estado simulado
    private int _state;
    private string _phase = "ocioso";
    private double _pos = -40;           // mm em relação ao sensor de referência (antes de referenciar, desconhecido)
    private bool _referenced;
    private int _gapSet = 100;
    private bool _grips;
    private int _faults;
    private bool _estop;
    private double? _target;
    private double _speed;
    private Action? _onArrive;
    private int _jogDir;
    private double _jogSpeed;
    private double _jogT;
    private double _clampT;
    private double _testStartPos;
    private double _testStartT;
    private double _force;               // leitura da célula (já com deriva e tara), como o firmware envia
    private const double ZeroDriftN = 0.32;   // deriva do zero da célula, para a tara ter efeito visível
    private const double TareMaxN = 36.0 * 0.04 * 9.80665;   // 4 % de 36 kg, como no firmware
    private double _tareN;
    private double _fmax;
    private double _dFmax;
    private double _dDrop;
    private bool _dropping;
    private double _dropT;
    private bool _ruptured;
    private double _ruptureD;
    private double _peakN;
    private uint _seq;
    private double _t;

    public SimulatedPicoLink(int? seed = null)
    {
        _rng = seed is int s ? new Random(s) : new Random();
    }

    public event Action<string>? LineReceived;
    public event Action<string>? Error;

    public bool IsOpen => _run;

    /// <summary>
    /// Fator de aceleração dos deslocamentos rápidos (referência, reposicionamento, retorno), só para a demonstração não
    /// esperar 40 s por movimento. O ensaio (20 mm/min) e o jog continuam na velocidade real. 1 = tempo real.
    /// </summary>
    public double FastMoveFactor { get; set; } = 8;

    /// <summary>Liga ou desliga uma emergência simulada (para ver a tela de falha).</summary>
    public void SetEmergency(bool active)
    {
        lock (_lock)
        {
            _estop = active;
        }
    }

    public void Open(string portName)
    {
        Close();
        lock (_lock)
        {
            _state = 0;
            _t = 0;
        }

        _run = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "SimuladorPico" };
        _thread.Start();
    }

    public void Close()
    {
        _run = false;
        _thread?.Join(500);
        _thread = null;
    }

    public void Dispose() => Close();

    public void SendLine(string line)
    {
        if (!_run)
        {
            throw new InvalidOperationException("Simulador desligado.");
        }

        string? reply;
        lock (_lock)
        {
            reply = HandleLine(line);
        }

        if (reply != null)
        {
            Emit(reply);
        }
    }

    private void Emit(string line)
    {
        try
        {
            LineReceived?.Invoke(line);
        }
        catch (Exception ex)
        {
            Error?.Invoke("Simulador: " + ex.Message);
        }
    }

    // ---------------- laço de simulação ----------------

    private void Loop()
    {
        var sw = Stopwatch.StartNew();
        var last = 0.0;
        var nextSample = 0.0;
        var nextStatus = 0.0;
        Emit(HelloLine());
        while (_run)
        {
            Thread.Sleep(2);
            var now = sw.Elapsed.TotalSeconds;
            var dt = now - last;
            last = now;
            var lines = new List<string>(4);
            lock (_lock)
            {
                Step(now, dt, lines);
                if (now >= nextSample)
                {
                    nextSample += SamplePeriodS;
                    lines.Add(SampleLine());
                }

                if (now >= nextStatus)
                {
                    nextStatus += StatusPeriodS;
                    lines.Add(StatusLine());
                }
            }

            foreach (var l in lines)
            {
                Emit(l);
            }
        }
    }

    private void Step(double now, double dt, List<string> lines)
    {
        _t = now;
        if (_state == 0 && now > 0.3)
        {
            SetState(1, lines);
        }

        // segurança: emergência vira falha travada; pulsos param
        if (_estop && (_faults & 4) == 0)
        {
            _faults |= 4;
            lines.Add(Evt("fault", $"\"code\":\"parada de emergencia\",\"bit\":4"));
            StopMotion();
            if (_state != 8)
            {
                SetState(8, lines);
            }
        }

        // movimento para um alvo
        if (_target is double tgt)
        {
            var step = _speed / 60.0 * dt;
            if (Math.Abs(tgt - _pos) <= step)
            {
                _pos = tgt;
                _target = null;
                var cb = _onArrive;
                var ps = _pendingState;   // lido ANTES do callback: o callback pode iniciar outro movimento
                _onArrive = null;
                _pendingState = null;
                cb?.Invoke();
                if (_target == null && _phase != "jog")
                {
                    _phase = cb == null ? "ocioso" : _phase;
                }

                if (ps is int st)
                {
                    _phase = "ocioso";
                    SetState(st, lines);
                }
            }
            else
            {
                _pos += Math.Sign(tgt - _pos) * step;
            }
        }

        // jog com homem-morto
        if (_jogDir != 0)
        {
            if (now - _jogT > JogTimeoutS)
            {
                _jogDir = 0;
                _phase = "ocioso";
            }
            else
            {
                _pos += _jogDir * _jogSpeed / 60.0 * dt;
            }
        }

        // ensaio
        if (_state == 5)
        {
            _pos += TestMmMin / 60.0 * dt;
            var d = _pos - _testStartPos;
            _force = PaperForce(d) + Noise(0.04) + ZeroDriftN - _tareN;
            if (_force > _fmax)
            {
                _fmax = _force;
                _dFmax = d;
            }

            var below = _fmax >= 1.0 && _force <= 0.9 * _fmax;
            if (below && !_dropping)
            {
                _dropping = true;
                _dropT = now;
                _dDrop = d;
            }
            else if (!below)
            {
                _dropping = false;
            }

            if (_dropping && now - _dropT >= 2.0)
            {
                lines.Add(ResultLine("ruptura", d, now));
                SetState(6, lines);
            }
            else if (d >= 30)
            {
                lines.Add(ResultLine("curso_maximo", d, now));
                SetState(6, lines);
            }
        }
        else
        {
            _force = (_grips && _state == 4 ? 0.4 : 0.0) + Noise(0.03) + ZeroDriftN - _tareN;
        }
    }

    private int? _pendingState;

    private double PaperForce(double dMm)
    {
        var l0 = Math.Max(_gapSet, 1);
        var eps = dMm / l0;                    // deformação (fração)
        if (!_ruptured && eps >= _ruptureD)
        {
            _ruptured = true;
        }

        if (_ruptured)
        {
            var after = (eps - _ruptureD) * l0;   // mm depois da ruptura
            return Math.Max(0, _peakN * 0.25 * Math.Exp(-after / 0.15));
        }

        // trecho quase linear seguido de escoamento suave, típico de papel
        var epsY = _ruptureD * 0.35;
        return _peakN * (0.82 * Math.Tanh(eps / epsY) + 0.18 * eps / _ruptureD);
    }

    private double Noise(double sd)
    {
        var u1 = 1.0 - _rng.NextDouble();
        var u2 = _rng.NextDouble();
        return sd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    private void SetState(int to, List<string> lines)
    {
        var from = _state;
        _state = to;
        lines.Add(Evt("state", $"\"from\":{from},\"to\":{to}"));
    }

    private void MoveTo(double target, double speed, string phase, Action? onArrive, int? stateOnArrive)
    {
        _jogDir = 0;
        _target = target;
        _speed = speed * Math.Max(1, FastMoveFactor);
        _phase = phase;
        _onArrive = onArrive;
        _pendingState = stateOnArrive;
    }

    private void StopMotion()
    {
        _target = null;
        _onArrive = null;
        _pendingState = null;
        _jogDir = 0;
        _phase = "ocioso";
    }

    private double ReadyTarget => -(RefOpenMm - _gapSet);
    private bool AtGap => _referenced && _target == null && _jogDir == 0 && Math.Abs(_pos - ReadyTarget) < 0.01;
    private bool Moving => _target != null || _jogDir != 0 || _state == 5;

    // ---------------- comandos ----------------

    private string? HandleLine(string line)
    {
        JsonElement r;
        try
        {
            using var doc = JsonDocument.Parse(line);
            r = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Ack(0, "?", false, 2, "json_invalido");
        }

        var t = r.TryGetProperty("t", out var tp) ? tp.GetString() : null;
        if (t == "hb")
        {
            _lastRx = _t;
            return null;
        }

        var id = r.TryGetProperty("id", out var ip) && ip.TryGetUInt32(out var iv) ? iv : 0u;
        var c = r.TryGetProperty("c", out var cp) ? cp.GetString() ?? "?" : "?";
        _lastRx = _t;
        if (t != "cmd")
        {
            return Ack(id, c, false, 2, "tipo_desconhecido");
        }

        var lines = new List<string>();
        string? ack = c switch
        {
            "hello" => HelloLine(),
            "status" => StatusLine(),
            "ref" => Do(id, c, (_state is 1 or 3) && _faults == 0 && !_grips, () =>
            {
                SetState(2, lines);
                MoveTo(0, FastMmMin, "ref: busca", () =>
                {
                    _referenced = true;
                    _phase = "ref: vai a pronto";
                    MoveTo(ReadyTarget, FastMmMin, "ref: vai a pronto", null, 3);
                }, null);
            }),
            "goto" => Do(id, c, _state == 3 && !_grips && _referenced && _target == null,
                () => MoveTo(ReadyTarget, FastMmMin, "reposicionando", () => _phase = "ocioso", null)),
            "clamp" => Do(id, c, _state == 3 && AtGap && Math.Abs(_force) <= 0.5, () =>
            {
                _grips = true;
                _clampT = _t;
                SetState(4, lines);
            }),
            "test" => Do(id, c, _state == 4 && _t - _clampT >= 0.5, () =>
            {
                _testStartPos = _pos;
                _testStartT = _t;
                _fmax = 0;
                _dFmax = 0;
                _dDrop = 0;
                _dropping = false;
                _ruptured = false;
                _peakN = 150 * (1 + 0.035 * Noise(1));          // CV ~3,5 % entre amostras
                _ruptureD = 0.020 * (1 + 0.08 * Noise(1));       // ~2 % de deformação na ruptura
                _phase = "ensaio";
                SetState(5, lines);
            }),
            "abort" => Do(id, c, _state is 2 or 3 or 4 or 5 or 7, () =>
            {
                switch (_state)
                {
                    case 2:
                        StopMotion();
                        SetState(1, lines);
                        break;
                    case 3:
                        StopMotion();
                        break;
                    case 4:
                        _grips = false;
                        SetState(3, lines);
                        break;
                    case 5:
                        StartReturn(lines);
                        break;
                }
            }),
            "return" => Do(id, c, _state == 6 || ((_state is 1 or 3) && _referenced), () => StartReturn(lines)),
            "open" => Do(id, c, _state is 1 or 3 or 6, () => _grips = false),
            "ack" => AckFault(id, lines),
            "jog" => Jog(id, r),
            "jog_stop" => JogStop(id),
            "gap" => Gap(id, r),
            "tare" => Tare(id),
            _ => Ack(id, c, false, 2, "comando_desconhecido"),
        };

        foreach (var l in lines)
        {
            // eventos gerados pelo comando saem logo depois do ack, como no firmware (ciclo seguinte)
            ThreadPool.QueueUserWorkItem(_ => Emit(l));
        }

        return ack;
    }

    private double _lastRx = -10;

    private string Do(uint id, string c, bool allowed, Action action)
    {
        if (!allowed)
        {
            return Ack(id, c, false, 1, "recusado_no_estado");
        }

        action();
        return Ack(id, c, true, 0, null);
    }

    private void StartReturn(List<string> lines)
    {
        SetState(7, lines);
        MoveTo(ReadyTarget, FastMmMin, "retorno", () => _grips = false, 3);
    }

    private string AckFault(uint id, List<string> lines)
    {
        if (_state != 8)
        {
            return Ack(id, "ack", false, 1, "recusado_no_estado");
        }

        if (_estop)
        {
            return Ack(id, "ack", false, 1, "causa_ainda_presente");
        }

        _faults = 0;
        SetState(1, lines);
        return Ack(id, "ack", true, 0, null);
    }

    private string? Jog(uint id, JsonElement r)
    {
        var dir = r.TryGetProperty("dir", out var dp) && dp.TryGetInt32(out var dv) ? dv : 0;
        var v = r.TryGetProperty("v", out var vp) && vp.ValueKind == JsonValueKind.Number ? vp.GetDouble() : 0;
        if (dir is not (1 or -1))
        {
            return Ack(id, "jog", false, 2, "dir_invalido");
        }

        if (_state is not (3 or 8))
        {
            return Ack(id, "jog", false, 1, "recusado_no_estado");
        }

        var max = _state == 8 ? 60 : 300;
        if (v < 1 || v > max)
        {
            return Ack(id, "jog", false, 2, "velocidade_fora_da_faixa");
        }

        if (_target != null)
        {
            return Ack(id, "jog", false, 3, "carro_ocupado");
        }

        var renew = _jogDir == dir;
        _jogDir = dir;
        _jogSpeed = v;
        _jogT = _t;
        _phase = "jog";
        return renew ? null : Ack(id, "jog", true, 0, null);
    }

    private string JogStop(uint id)
    {
        _jogDir = 0;
        if (_phase == "jog")
        {
            _phase = "ocioso";
        }

        return Ack(id, "jog_stop", true, 0, null);
    }

    private string Gap(uint id, JsonElement r)
    {
        var mm = r.TryGetProperty("mm", out var mp) && mp.TryGetInt32(out var mv) ? mv : 0;
        if (mm < 40 || mm > 250 || Moving)
        {
            return Ack(id, "gap", false, 2, "fora_da_faixa_ou_ocupado");
        }

        _gapSet = mm;
        return Ack(id, "gap", true, 0, null);
    }

    /// <summary>Mesmas regras do firmware (app/tare_guard): estado, carro parado, garras abertas, faixa de 4 %.</summary>
    private string Tare(uint id)
    {
        if (_state is not (1 or 3 or 6))
        {
            return Ack(id, "tare", false, 1, "recusado_no_estado");
        }

        if (Moving)
        {
            return Ack(id, "tare", false, 1, "carro_ocupado");
        }

        if (_grips)
        {
            return Ack(id, "tare", false, 1, "garras_fechadas");
        }

        var untared = _force + _tareN;
        if (Math.Abs(untared) > TareMaxN)
        {
            return Ack(id, "tare", false, 1, "tara_fora_da_faixa");
        }

        _tareN = untared;
        _force = untared - _tareN;
        return Ack(id, "tare", true, 0, null);
    }

    // ---------------- linhas enviadas (mesmo formato do firmware) ----------------

    private static string F(double v, int dec) => v.ToString("F" + dec, CultureInfo.InvariantCulture);

    private static string Ack(uint id, string c, bool ok, int res, string? why) =>
        $"{{\"t\":\"ack\",\"id\":{id},\"c\":\"{c}\",\"ok\":{(ok ? "true" : "false")},\"res\":{res},\"why\":{(why == null ? "null" : "\"" + why + "\"")}}}";

    private string Evt(string e, string fields) => $"{{\"t\":\"evt\",\"e\":\"{e}\",\"ms\":{Ms},{fields}}}";

    private uint Ms => (uint)(_t * 1000);

    private static string HelloLine() =>
        "{\"t\":\"hello\",\"proto\":1,\"dev\":\"tracao-fw\",\"fw\":\"simulador\",\"cap_g\":36000,\"sps\":80,\"steps_mm\":1280,\"ref_open_mm\":300,\"gap_min\":40,\"gap_max\":250}";

    private string SampleLine()
    {
        var inTest = _state is 5 or 6;
        var d = inTest ? F(_pos - _testStartPos, 4) : "null";
        var x = _referenced ? F(_pos, 4) : "null";
        var raw = (int)((_force + _tareN) * 4260.6) + 1200;   // ~417828 contagens/kgf; a leitura bruta não tem tara
        return $"{{\"t\":\"s\",\"seq\":{_seq++},\"us\":{(ulong)(_t * 1e6)},\"f\":{F(_force, 3)},\"raw\":{raw},\"x\":{x},\"d\":{d}}}";
    }

    private string StatusLine()
    {
        string B(bool b) => b ? "true" : "false";
        var gap = _referenced ? F(RefOpenMm + _pos, 3) : "null";
        var testMs = _state == 5 ? ((uint)((_t - _testStartT) * 1000)).ToString(CultureInfo.InvariantCulture) : "null";
        var link = _t - _lastRx <= 1.0;
        return $"{{\"t\":\"st\",\"ms\":{Ms},\"state\":{_state},\"phase\":\"{_phase}\",\"mv\":{B(Moving)},\"ref\":{B(_referenced)}," +
               $"\"gap\":{gap},\"gap_set\":{_gapSet},\"grips\":{B(_grips)},\"in\":{{\"ref\":{B(Math.Abs(_pos) < 0.5)},\"lmin\":false," +
               $"\"lmax\":false,\"estop\":{B(_estop)}}},\"flt\":{_faults},\"lc\":0,\"cal\":true,\"f\":{F(_force, 3)},\"tare\":{F(_tareN, 3)}," +
               $"\"link\":{B(link)},\"t_test\":{testMs}}}";
    }

    private string ResultLine(string end, double d, double now)
    {
        var dur = (uint)((now - _testStartT) * 1000);
        return $"{{\"t\":\"res\",\"ms\":{Ms},\"end\":\"{end}\",\"fmax\":{F(_fmax, 3)},\"x_fmax\":{F(_dFmax, 4)}," +
               $"\"x_drop\":{F(end == "ruptura" ? _dDrop : d, 4)},\"travel\":{F(d, 4)},\"dur_ms\":{dur},\"gap\":{_gapSet}}}";
    }
}
