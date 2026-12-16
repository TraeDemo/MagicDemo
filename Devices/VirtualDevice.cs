using System.Globalization;
using System.Text;

namespace Magic.Demo.Devices;

/// <summary>
/// 无真实 IO 的虚拟 Hitek 设备。所有公开操作均可在 Blazor UI 或后台线程调用；
/// 运行状态由同一把锁保护，参数对象仍可直接用于 Razor 表单绑定。
/// </summary>
public class VirtualDevice : IDisposable
{
    private readonly object _sync = new();
    private readonly List<ProtocolTrace> _traffic = new();
    private readonly List<DeviceEventRecord> _events = new();
    private readonly Dictionary<int, StepConfiguration> _downloadedSteps = new();
    private readonly Random _random;
    private readonly Timer _timer;

    private RunSession? _run;
    private TestStatistics _statistics = new();
    private DeviceSelfCheckState _selfCheckState = DeviceSelfCheckState.Passed;
    private string _selfCheckMessage = "自检通过（模拟）";
    private DateTimeOffset? _lastSelfCheckAt = DateTimeOffset.Now;
    private bool _online = true;
    private bool _disposed;
    private bool _applyingProtocolParameters;
    private string _lastError = string.Empty;
    private string _lastReceivedHex = string.Empty;
    private string _lastSentHex = string.Empty;
    private string _lastReceiveDescription = "尚未接收报文";
    private string _lastSendDescription = "尚未发送报文";
    private double _currentVoltage;
    private double _currentMilliamps;

    public VirtualDevice(
        string id,
        DeviceKind kind,
        string? displayName = null,
        string? version = null,
        int randomSeed = 0)
    {
        Id = id;
        Kind = kind;
        Model = kind.ToString();
        Name = displayName ?? (kind == DeviceKind.DEC3000 ? "Hitek DEC3000" : "Hitek M4010");
        DeviceCode = (byte)(kind == DeviceKind.DEC3000 ? 0x01 : 0x02);
        Version = version ?? (kind == DeviceKind.DEC3000 ? "DEC3000 v3.2.1" : "M4010 v1.8.0");
        _random = new Random(randomSeed == 0 ? (kind == DeviceKind.DEC3000 ? 3000 : 4010) : randomSeed);

        Parameters = new DeviceParameters();
        if(kind == DeviceKind.M4010)
        {
            Parameters.OutputVoltageVolts = 500;
            Parameters.CurrentUpperMilliamps = 10;
            Parameters.TestTimeSeconds = 1;
        }
        Parameters.Changed += OnParameterChanged;

        Snapshot = BuildSnapshotLocked();
        _timer = new Timer(OnTimer, null, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100));
    }

    /// <summary>设备唯一标识。</summary>
    public string Id { get; }

    /// <summary>页面显示名称。</summary>
    public string Name { get; }

    /// <summary>型号名称。</summary>
    public string Model { get; }

    /// <summary>设备类型。</summary>
    public DeviceKind Kind { get; }

    /// <summary>识别应答中的设备代码：DEC3000=1，M4010=2。</summary>
    public byte DeviceCode { get; }

    /// <summary>模拟固件版本。</summary>
    public string Version { get; }

    /// <summary>参考设备串口速率，仅用于展示，不打开串口。</summary>
    public int Baudrate => 115200;

    /// <summary>可直接绑定到 Blazor 输入控件的参数。</summary>
    public DeviceParameters Parameters { get; }

    /// <summary>最近一次不可变状态快照。</summary>
    public DeviceSnapshot Snapshot { get; private set; }

    /// <summary>是否按真实时间自动推进测试；false 时可调用 Tick 手动推进。</summary>
    public bool AutoAdvance { get; set; } = true;

    /// <summary>设备状态或参数变化后触发，参数变化时 PropertyName 为对应属性名。</summary>
    public event EventHandler<DeviceChangedEventArgs>? Changed;

    /// <summary>获取当前在线状态。</summary>
    public bool IsOnline
    {
        get { lock(_sync) return _online; }
    }

    /// <summary>获取当前是否在线，等价于 <see cref="IsOnline"/>。</summary>
    public bool Online => IsOnline;

    /// <summary>自检结果：通过=true，失败=false，检查中/未知=null。</summary>
    public bool? IsChecked
    {
        get
        {
            lock(_sync)
            {
                return _selfCheckState switch
                {
                    DeviceSelfCheckState.Passed => true,
                    DeviceSelfCheckState.Failed => false,
                    _ => null
                };
            }
        }
    }

    /// <summary>获取当前是否正在测试。</summary>
    public bool IsRunning
    {
        get { lock(_sync) return _run?.State == DeviceRunState.Running; }
    }

    /// <summary>获取最近一次运行进度（0～100）。</summary>
    public double Progress => GetSnapshot().Progress;

    /// <summary>获取累计测试统计。</summary>
    public TestStatistics Statistics
    {
        get { lock(_sync) return _statistics; }
    }

    /// <summary>获取最近一次运行快照；没有运行记录时为 null。</summary>
    public TestRunSnapshot? CurrentRun => GetSnapshot().Run;

    /// <summary>获取最近一次错误或启动拒绝原因。</summary>
    public string LastError
    {
        get { lock(_sync) return _lastError; }
    }

    /// <summary>获取独立的最新状态快照。</summary>
    public DeviceSnapshot GetSnapshot()
    {
        lock(_sync)
        {
            Snapshot = BuildSnapshotLocked();
            return Snapshot;
        }
    }

    /// <summary>获取最近报文（旧到新）。</summary>
    public IReadOnlyList<ProtocolTrace> GetTraffic()
    {
        lock(_sync) return _traffic.Select(CloneTrace).ToArray();
    }

    /// <summary>获取最近设备事件（旧到新）。</summary>
    public IReadOnlyList<DeviceEventRecord> GetEvents()
    {
        lock(_sync) return _events.ToArray();
    }

    /// <summary>获取当前/最近一次运行的测试步快照。</summary>
    public IReadOnlyList<TestStepSnapshot> GetSteps()
    {
        lock(_sync) return BuildRunLocked()?.Steps ?? Array.Empty<TestStepSnapshot>();
    }

    /// <summary>设置在线/离线。离线后不应答任何协议命令。</summary>
    public void SetOnline(bool online)
    {
        lock(_sync)
        {
            if(_online == online)
                return;
            _online = online;
            if(!online && _run?.State == DeviceRunState.Running)
                StopLocked("设备离线，测试中止");
            AddEventLocked("连接", online ? "设备已上线" : "设备已离线");
        }
        EmitChanged(nameof(IsOnline), "Connection");
    }

    /// <summary>模拟联机检查；不产生真实 IO。</summary>
    public bool CheckOnline()
    {
        lock(_sync) return _online;
    }

    /// <summary>执行模拟自检。温度达到 85℃或强制故障时失败。</summary>
    public SelfCheckResult RunSelfCheck()
    {
        SelfCheckResult result;
        lock(_sync)
        {
            _selfCheckState = DeviceSelfCheckState.Checking;
            var failed = !_online || Parameters.ForceSelfCheckFailure || Parameters.TemperatureCelsius >= 85;
            if(!_online)
                result = new SelfCheckResult
                {
                    Passed = false,
                    State = DeviceSelfCheckState.Failed,
                    Message = "设备离线，无法完成自检",
                    Version = Version,
                    TemperatureCelsius = Parameters.TemperatureCelsius
                };
            else if(Parameters.ForceSelfCheckFailure)
                result = new SelfCheckResult
                {
                    Passed = false,
                    State = DeviceSelfCheckState.Failed,
                    Message = "模拟自检失败：继电器/测量回路异常",
                    Version = Version,
                    TemperatureCelsius = Parameters.TemperatureCelsius
                };
            else if(Parameters.TemperatureCelsius >= 85)
                result = new SelfCheckResult
                {
                    Passed = false,
                    State = DeviceSelfCheckState.Failed,
                    Message = $"温度过高（{Parameters.TemperatureCelsius:0.#}℃），自检失败",
                    Version = Version,
                    TemperatureCelsius = Parameters.TemperatureCelsius
                };
            else
                result = new SelfCheckResult
                {
                    Passed = true,
                    State = DeviceSelfCheckState.Passed,
                    Message = $"自检通过，温度 {Parameters.TemperatureCelsius:0.#}℃",
                    Version = Version,
                    TemperatureCelsius = Parameters.TemperatureCelsius
                };

            _selfCheckState = result.State;
            _selfCheckMessage = result.Message;
            _lastSelfCheckAt = DateTimeOffset.Now;
            if(!result.Passed)
                _lastError = result.Message;
            AddEventLocked("自检", result.Message);
        }
        EmitChanged(nameof(RunSelfCheck), "SelfCheck");
        return result;
    }

    /// <summary>异步自检入口，便于 Blazor 按钮直接 await。</summary>
    public Task<SelfCheckResult> SelfCheckAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(RunSelfCheck());
    }

    /// <summary>检查指定启动来源是否允许启动。</summary>
    public bool CanStart(DeviceStartMode source, out string reason)
    {
        lock(_sync)
        {
            if(!_online)
            {
                reason = "设备离线";
                return false;
            }
            if(Parameters.StartLock)
            {
                reason = "启动锁定已生效";
                return false;
            }
            if(_run?.State == DeviceRunState.Running)
            {
                reason = "测试已在运行";
                return false;
            }
            if(Parameters.StartMode == DeviceStartMode.None || (Parameters.StartMode & source) == 0)
            {
                reason = $"当前启动方式 {Parameters.StartMode} 不允许 {source} 启动";
                return false;
            }
            var errors = Parameters.Validate();
            if(errors.Count > 0)
            {
                reason = string.Join("；", errors);
                return false;
            }
            reason = string.Empty;
            return true;
        }
    }

    /// <summary>启动一次模拟测试。默认使用界面启动权限。</summary>
    /// <param name="source">启动来源；协议 0FEE 使用 Remote。</param>
    /// <param name="autoAdvance">可覆盖 <see cref="AutoAdvance"/>。</param>
    public bool StartTest(DeviceStartMode source = DeviceStartMode.Interface, bool? autoAdvance = null)
    {
        bool started;
        lock(_sync)
        {
            started = StartLocked(source, autoAdvance, out _);
        }
        EmitChanged(nameof(StartTest), "Run");
        return started;
    }

    /// <summary>停止当前测试，并将未完成步骤标记为 Stop/中止。</summary>
    public bool StopTest()
    {
        bool stopped;
        lock(_sync)
        {
            stopped = StopLocked("用户停止");
        }
        EmitChanged(nameof(StopTest), "Run");
        return stopped;
    }

    /// <summary>推进指定秒数。autoAdvance=false 时也可手动调用。</summary>
    public void Tick(double seconds)
    {
        if(double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0)
            return;

        var running = false;
        lock(_sync)
        {
            running = _run?.State == DeviceRunState.Running;
            if(running)
                AdvanceLocked(Math.Min(seconds, 3600));
        }
        if(running)
            EmitChanged(nameof(Tick), "Progress");
    }

    /// <summary>按距上次推进的真实时间推进。</summary>
    public void Tick()
    {
        lock(_sync)
        {
            if(_run?.State != DeviceRunState.Running)
                return;
            var now = DateTimeOffset.UtcNow;
            var seconds = Math.Max(0, (now - _run.LastAdvanceAt).TotalSeconds);
            _run.LastAdvanceAt = now;
            if(seconds > 0)
                AdvanceLocked(seconds);
        }
        EmitChanged(nameof(Tick), "Progress");
    }

    /// <summary>清空累计统计，不影响当前运行。</summary>
    public void ResetStatistics()
    {
        lock(_sync)
        {
            _statistics = new TestStatistics();
            AddEventLocked("统计", "累计统计已清零");
        }
        EmitChanged(nameof(ResetStatistics), "Statistics");
    }

    /// <summary>清空最近收发记录。</summary>
    public void ClearTraffic()
    {
        lock(_sync)
        {
            _traffic.Clear();
            _lastReceivedHex = string.Empty;
            _lastSentHex = string.Empty;
            _lastReceiveDescription = "尚未接收报文";
            _lastSendDescription = "尚未发送报文";
        }
        EmitChanged(nameof(ClearTraffic), "Traffic");
    }

    /// <summary>清空最近事件。</summary>
    public void ClearEvents()
    {
        lock(_sync) _events.Clear();
        EmitChanged(nameof(ClearEvents), "Events");
    }

    /// <summary>批量下发一次运行的步骤参数；索引对应启用测试项，避免全局参数被最后一项覆盖。</summary>
    public void ReplaceDownloadedSteps(IEnumerable<DeviceStepConfiguration> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var configurations = steps.Take(20).Select((step, index) => new StepConfiguration
        {
            Index = index,
            Kind = step.Kind,
            VoltageVolts = Math.Max(0, step.VoltageVolts),
            CurrentUpperMilliamps = Math.Max(0, step.CurrentUpperMilliamps),
            CurrentLowerMilliamps = Math.Max(0, step.CurrentLowerMilliamps),
            ResistanceUpperMegaohms = Math.Max(0, step.ResistanceUpperMegaohms),
            ResistanceLowerMegaohms = Math.Max(0, step.ResistanceLowerMegaohms),
            HoldSeconds = Math.Clamp(step.HoldSeconds, 0.1, 999.9),
            RampUpSeconds = Math.Max(0, Parameters.RampUpSeconds),
            RampDownSeconds = Math.Max(0, Parameters.RampDownSeconds),
            FrequencyHz = Parameters.FrequencyHz,
            CurrentRange = Parameters.CurrentRange
        }).ToList();
        if (configurations.Count == 0) throw new ArgumentException("至少需要一个测试步骤。", nameof(steps));
        lock (_sync)
        {
            if (_run?.State == DeviceRunState.Running) throw new InvalidOperationException("测试运行中不能替换步骤参数。");
            Parameters.StepCount = configurations.Count;
            _downloadedSteps.Clear();
            foreach (var config in configurations) _downloadedSteps[config.Index] = config;
            _applyingProtocolParameters = true;
            try
            {
                Parameters.TestKind = configurations[0].Kind;
                Parameters.OutputVoltageVolts = configurations[0].VoltageVolts;
                Parameters.CurrentUpperMilliamps = configurations[0].CurrentUpperMilliamps;
                Parameters.CurrentLowerMilliamps = configurations[0].CurrentLowerMilliamps;
                Parameters.TestTimeSeconds = configurations[0].HoldSeconds;
            }
            finally { _applyingProtocolParameters = false; }
        }
        EmitChanged("Steps", "Parameter");
    }

    /// <summary>清除通过 5A18 下载的步骤参数，后续运行使用全局参数和 StepCount。</summary>
    public void ClearDownloadedSteps()
    {
        lock(_sync)
        {
            _downloadedSteps.Clear();
            AddEventLocked("参数", "已清除下载的测试步参数");
        }
        EmitChanged(nameof(ClearDownloadedSteps), "Parameters");
    }

    /// <summary>标记当前全局参数已由页面加载到设备；不伪造一条真实串口报文。</summary>
    public void LoadParameters()
    {
        lock(_sync) AddEventLocked("参数", "页面参数已应用到模拟器");
        EmitChanged(nameof(LoadParameters), "Parameters");
    }

    /// <summary>处理一帧或一段数据；可能包含多帧。每个帧产生一个协议结果。</summary>
    public IReadOnlyList<ProtocolResult> ProcessData(ReadOnlySpan<byte> data)
    {
        var input = data.ToArray();
        var results = new List<ProtocolResult>();
        var offset = 0;

        while(offset < input.Length)
        {
            var remaining = input.AsSpan(offset);
            if(HitekFrame.TryParse(remaining, out var frame, out var consumed, out _))
            {
                results.Add(HandleFrame(frame!.Raw));
                offset += consumed;
                continue;
            }

            if(consumed > 0)
            {
                var bad = remaining[..consumed].ToArray();
                results.Add(HandleFrame(bad));
                offset += consumed;
                continue;
            }

            results.Add(HandleFrame(remaining.ToArray()));
            break;
        }

        return results;
    }

    /// <summary>处理一条完整请求或一段不完整/非法数据。</summary>
    public ProtocolResult HandleFrame(byte[] data)
    {
        ProtocolResult result;
        lock(_sync)
        {
            if(!HitekFrame.TryParse(data, out var frame, out _, out var error))
            {
                var raw = data.ToArray();
                var description = $"接收解析失败：{error}";
                RecordTrafficLocked(ProtocolDirection.Received, raw, description, false);
                _lastError = error;
                result = ProtocolResult.Invalid(error, description);
            }
            else
            {
                result = HandleValidFrameLocked(frame!);
            }
        }
        EmitChanged(nameof(HandleFrame), "Protocol");
        return result;
    }

    /// <summary>异步处理入口，便于页面或脚本以 await 方式调用；内部无 IO。</summary>
    public Task<ProtocolResult> HandleFrameAsync(byte[] data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(HandleFrame(data));
    }

    /// <summary>生成一帧用于调试的命令，不发送。</summary>
    public static byte[] CreateFrame(ushort address, params byte[] data)
        => HitekFrame.Create(address, data).Raw;

    public void Dispose()
    {
        if(_disposed)
            return;
        _disposed = true;
        _timer.Dispose();
        Parameters.Changed -= OnParameterChanged;
        GC.SuppressFinalize(this);
    }

    private bool StartLocked(DeviceStartMode source, bool? autoAdvance, out string reason)
    {
        if(!_online)
        {
            reason = "设备离线";
            return false;
        }
        if(Parameters.StartLock)
        {
            reason = "启动锁定已生效";
            _lastError = reason;
            AddEventLocked("启动", reason);
            return false;
        }
        if(_run?.State == DeviceRunState.Running)
        {
            reason = "测试已在运行";
            return false;
        }
        if(Parameters.StartMode == DeviceStartMode.None || (Parameters.StartMode & source) == 0)
        {
            reason = $"当前启动方式 {Parameters.StartMode} 不允许 {source} 启动";
            _lastError = reason;
            AddEventLocked("启动", reason);
            return false;
        }
        var errors = Parameters.Validate();
        if(errors.Count > 0)
        {
            reason = string.Join("；", errors);
            _lastError = reason;
            AddEventLocked("启动", reason);
            return false;
        }

        if(autoAdvance.HasValue)
            AutoAdvance = autoAdvance.Value;

        var count = _downloadedSteps.Count > 0
            ? _downloadedSteps.Keys.Max() + 1
            : Parameters.StepCount;
        count = Math.Clamp(count, 1, 20);
        var now = DateTimeOffset.UtcNow;
        var session = new RunSession
        {
            RunId = Guid.NewGuid(),
            RunNumber = _statistics.Runs + 1,
            StartedAt = now,
            LastAdvanceAt = now
        };

        for(var i = 0; i < count; i++)
        {
            var config = _downloadedSteps.TryGetValue(i, out var downloaded)
                ? downloaded.Clone()
                : StepConfiguration.FromParameters(i, Parameters);
            session.Steps.Add(new StepRuntime
            {
                Config = config,
                Order = i + 1
            });
        }

        _run = session;
        _statistics = _statistics with { Runs = _statistics.Runs + 1 };
        _lastError = string.Empty;
        _currentVoltage = 0;
        _currentMilliamps = 0;
        session.Steps[0].Status = DeviceStepStatus.Testing;
        session.Steps[0].StartedAt = now;
        AddEventLocked("启动", $"第 {session.RunNumber} 次测试启动，共 {count} 步，来源 {source}");
        AddEventLocked("步骤", $"步骤 1/{count} 开始：{session.Steps[0].Config.Kind}");
        reason = string.Empty;
        return true;
    }

    private bool StopLocked(string message)
    {
        if(_run?.State != DeviceRunState.Running)
            return false;

        var now = DateTimeOffset.UtcNow;
        _run.State = DeviceRunState.Stopped;
        _run.EndedAt = now;
        for(var i = 0; i < _run.Steps.Count; i++)
        {
            var step = _run.Steps[i];
            if(step.Finalized)
                continue;
            step.Finalized = true;
            step.Status = DeviceStepStatus.Stop;
            step.SubStatus = DeviceSubStatus.None;
            step.CompletedAt = now;
            _statistics = _statistics with { Aborted = _statistics.Aborted + 1, TotalSteps = _statistics.TotalSteps + 1 };
        }

        _currentVoltage = 0;
        _currentMilliamps = 0;
        AddEventLocked("停止", message);
        AddEventLocked("运行", $"测试已停止：{message}");
        return true;
    }

    private void AdvanceLocked(double seconds)
    {
        var remaining = seconds;
        while(remaining > 0 && _run?.State == DeviceRunState.Running)
        {
            var session = _run;
            if(session.CurrentIndex < 0 || session.CurrentIndex >= session.Steps.Count)
            {
                FinishRunLocked(DeviceRunState.Completed, "没有可执行的测试步");
                return;
            }

            var step = session.Steps[session.CurrentIndex];
            var config = step.Config;
            var hold = config.HoldSeconds <= 0 ? 1.0 : config.HoldSeconds;
            var rampUp = Math.Max(0, config.RampUpSeconds);
            var rampDown = Math.Max(0, config.RampDownSeconds);
            var total = Math.Max(0.05, rampUp + hold + rampDown);
            var needed = Math.Max(0, total - step.Elapsed);

            if(remaining < needed)
            {
                step.Elapsed += remaining;
                session.Elapsed += remaining;
                UpdateLiveValuesLocked(step, false);
                remaining = 0;
                break;
            }

            step.Elapsed = total;
            session.Elapsed += needed;
            remaining -= needed;
            CompleteStepLocked(step);
            var failed = step.Status != DeviceStepStatus.OK;
            var abortRemaining = failed && !Parameters.ContinueOnNg;

            if(abortRemaining)
            {
                AbortRemainingStepsLocked(session, "NG 后按配置停止后续步骤");
                FinishRunLocked(DeviceRunState.Completed, $"测试结束：{step.Status}，后续步骤已中止");
                return;
            }

            if(session.CurrentIndex >= session.Steps.Count - 1)
            {
                FinishRunLocked(DeviceRunState.Completed, "全部测试步结束");
                return;
            }

            session.CurrentIndex++;
            var next = session.Steps[session.CurrentIndex];
            next.Status = DeviceStepStatus.Testing;
            next.StartedAt = DateTimeOffset.Now;
            AddEventLocked("步骤", $"步骤 {next.Order}/{session.Steps.Count} 开始：{next.Config.Kind}");
        }
    }

    private void UpdateLiveValuesLocked(StepRuntime step, bool finalMeasurement)
    {
        var config = step.Config;
        var hold = config.HoldSeconds <= 0 ? 1.0 : config.HoldSeconds;
        var rampUp = Math.Max(0, config.RampUpSeconds);
        var rampDown = Math.Max(0, config.RampDownSeconds);
        var t = finalMeasurement ? rampUp + hold : step.Elapsed;

        double factor;
        if(t < rampUp && rampUp > 0)
        {
            factor = t / rampUp;
            step.SubStatus = DeviceSubStatus.RampUp;
        }
        else if(t < rampUp + hold)
        {
            factor = 1;
            var inHold = t - rampUp;
            step.SubStatus = inHold < Math.Min(0.25, hold * 0.2)
                ? DeviceSubStatus.JudgeDelay
                : DeviceSubStatus.Test;
        }
        else if(rampDown > 0 && t < rampUp + hold + rampDown)
        {
            factor = Math.Max(0, 1 - (t - rampUp - hold) / rampDown);
            step.SubStatus = DeviceSubStatus.RampDown;
        }
        else
        {
            factor = finalMeasurement ? 1 : 0;
            step.SubStatus = finalMeasurement ? DeviceSubStatus.Test : DeviceSubStatus.Discharge;
        }

        var noisePercent = Math.Max(0, Parameters.NoisePercent)
            + Math.Max(0, Parameters.TemperatureCelsius - 25) * 0.02;
        var noise = 1 + (_random.NextDouble() * 2 - 1) * noisePercent / 100.0;
        var upper = config.CurrentUpperMilliamps;
        var baseCurrent = upper > 0
            ? upper * Math.Max(0.01, Parameters.LoadFactorPercent) / 100.0
            : Math.Max(0.001, config.VoltageVolts / 100000.0);

        step.Voltage = config.VoltageVolts * factor;
        step.CurrentMilliamps = Math.Max(0, baseCurrent * factor * noise);
        step.FrequencyHz = config.FrequencyHz;
        step.TemperatureCelsius = Parameters.TemperatureCelsius;
        step.PowerWatts = step.Voltage * step.CurrentMilliamps / 1000.0;
        step.PowerFactor = config.FrequencyHz <= 0
            ? 1
            : Math.Clamp(0.94 + (_random.NextDouble() - 0.5) * 0.02, 0.8, 1);
        step.ResistanceMegaohms = step.CurrentMilliamps > 0.000001
            ? step.Voltage / (step.CurrentMilliamps * 1000.0)
            : 0;
        if(config.Kind == DeviceTestKind.IR)
        {
            var target = config.ResistanceLowerMegaohms > 0
                ? config.ResistanceLowerMegaohms * 1.25
                : config.ResistanceUpperMegaohms > 0 ? config.ResistanceUpperMegaohms * .6 : 100;
            step.ResistanceMegaohms = Math.Max(0, target * Math.Max(0, factor) * noise);
            step.CurrentMilliamps = step.ResistanceMegaohms > 0
                ? step.Voltage / (step.ResistanceMegaohms * 1000.0) : 0;
        }
        else if(config.Kind is DeviceTestKind.GB or DeviceTestKind.DGB)
        {
            var target = config.ResistanceUpperMegaohms > 0 ? config.ResistanceUpperMegaohms * .5 : .05;
            step.ResistanceMegaohms = Math.Max(0, target * Math.Max(0, factor) * noise);
        }

        _currentVoltage = step.Voltage;
        _currentMilliamps = step.CurrentMilliamps;
    }

    private void CompleteStepLocked(StepRuntime step)
    {
        UpdateLiveValuesLocked(step, true);
        var status = DetermineStatusLocked(step);
        step.Status = status;
        step.SubStatus = DeviceSubStatus.None;
        step.Finalized = true;
        step.CompletedAt = DateTimeOffset.Now;

        if(status == DeviceStepStatus.OK)
        {
            _statistics = _statistics with
            {
                Passed = _statistics.Passed + 1,
                TotalSteps = _statistics.TotalSteps + 1
            };
            AddEventLocked("结果", $"步骤 {step.Order} OK：{FormatMain(step)} / {FormatSub(step)}", step.Config.Index);
        }
        else
        {
            _statistics = _statistics with
            {
                Failed = _statistics.Failed + 1,
                TotalSteps = _statistics.TotalSteps + 1
            };
            _lastError = $"步骤 {step.Order} NG：{status}";
            AddEventLocked("结果", $"步骤 {step.Order} NG：{status}，{FormatMain(step)} / {FormatSub(step)}", step.Config.Index);
        }

        _currentVoltage = 0;
        _currentMilliamps = 0;
    }

    private DeviceStepStatus DetermineStatusLocked(StepRuntime step)
    {
        var forced = Parameters.ResultMode;
        if(forced == SimulationResultMode.AlwaysOk)
            return DeviceStepStatus.OK;
        if(forced == SimulationResultMode.AlwaysNg)
            return DeviceStepStatus.OverMax;
        if(forced == SimulationResultMode.OverMax)
            return DeviceStepStatus.OverMax;
        if(forced == SimulationResultMode.OverMin)
            return DeviceStepStatus.OverMin;
        if(forced == SimulationResultMode.ArcFault)
            return DeviceStepStatus.NgArc;
        if(forced == SimulationResultMode.HardwareFault)
            return DeviceStepStatus.NgHard;
        if(forced == SimulationResultMode.OpenCircuit)
            return DeviceStepStatus.NgOpenProtect;

        var config = step.Config;
        if(config.Kind is DeviceTestKind.IR or DeviceTestKind.GB or DeviceTestKind.DGB)
        {
            if(config.ResistanceUpperMegaohms > 0 && step.ResistanceMegaohms > config.ResistanceUpperMegaohms)
                return DeviceStepStatus.OverMax;
            if(config.ResistanceLowerMegaohms > 0 && step.ResistanceMegaohms < config.ResistanceLowerMegaohms)
                return DeviceStepStatus.OverMin;
        }
        if(config.CurrentUpperMilliamps > 0 && step.CurrentMilliamps > config.CurrentUpperMilliamps)
            return DeviceStepStatus.OverMax;
        if(config.CurrentLowerMilliamps > 0 && step.CurrentMilliamps < config.CurrentLowerMilliamps)
            return DeviceStepStatus.OverMin;
        if(config.VoltageUpperVolts > 0 && step.Voltage > config.VoltageUpperVolts)
            return DeviceStepStatus.OverMax;
        if(config.VoltageLowerVolts > 0 && step.Voltage < config.VoltageLowerVolts)
            return DeviceStepStatus.OverMin;
        if(Parameters.NgRatePercent > 0 && _random.NextDouble() * 100 < Parameters.NgRatePercent)
        {
            return _random.Next(3) switch
            {
                0 => DeviceStepStatus.OverMax,
                1 => DeviceStepStatus.OverMin,
                _ => DeviceStepStatus.NgArc
            };
        }

        return DeviceStepStatus.OK;
    }

    private void AbortRemainingStepsLocked(RunSession session, string message)
    {
        var now = DateTimeOffset.Now;
        for(var i = session.CurrentIndex + 1; i < session.Steps.Count; i++)
        {
            var step = session.Steps[i];
            if(step.Finalized)
                continue;
            step.Finalized = true;
            step.Status = DeviceStepStatus.Stop;
            step.CompletedAt = now;
            _statistics = _statistics with
            {
                Aborted = _statistics.Aborted + 1,
                TotalSteps = _statistics.TotalSteps + 1
            };
        }
        AddEventLocked("停止", message);
    }

    private void FinishRunLocked(DeviceRunState state, string message)
    {
        if(_run is null)
            return;
        _run.State = state;
        _run.EndedAt = DateTimeOffset.Now;
        _run.Message = message;
        _currentVoltage = 0;
        _currentMilliamps = 0;
        var failed = _run.Steps.Count(s => s.Finalized && s.Status != DeviceStepStatus.OK && s.Status != DeviceStepStatus.Stop);
        AddEventLocked("运行", $"{message}；合格 {_run.Steps.Count(s => s.Status == DeviceStepStatus.OK)}，NG {failed}", null);
    }

    private ProtocolResult HandleValidFrameLocked(HitekFrame frame)
    {
        var address = frame.Address;
        var data = frame.Data;
        var general = frame.Describe();
        RecordTrafficLocked(ProtocolDirection.Received, frame.Raw, general, true);

        if(!_online)
        {
            _lastError = "设备离线，命令未应答";
            return new ProtocolResult
            {
                IsValid = true,
                Answered = false,
                Description = general,
                Error = _lastError
            };
        }

        switch(address)
        {
            case 0xF0E0:
                return SendFrameLocked(
                    HitekFrame.Create(address, new[] { DeviceCode }, 0x83),
                    $"识别应答：{Name}，设备代码 0x{DeviceCode:X2}");

            case 0xF080:
            {
                var versionBytes = Encoding.ASCII.GetBytes(Version);
                return SendFrameLocked(
                    HitekFrame.Create(address, versionBytes, 0x83),
                    $"版本应答：{Version}");
            }

            case 0xF00A:
                return QueryStepLocked(data);

            case 0xF090:
            {
                var passed = !Parameters.ForceSelfCheckFailure && Parameters.TemperatureCelsius < 85;
                _selfCheckState = passed ? DeviceSelfCheckState.Passed : DeviceSelfCheckState.Failed;
                _selfCheckMessage = passed ? "协议自检通过" : "协议自检失败";
                _lastSelfCheckAt = DateTimeOffset.Now;
                AddEventLocked("自检", _selfCheckMessage);
                return SendAckLocked(address, passed ? (byte)0 : (byte)1, _selfCheckMessage);
            }

            case 0x5A1A:
                return LoadSystemParametersLocked(data);

            case 0x5A18:
                return LoadTestStepLocked(data, general);

            case 0x0FEE:
            {
                var offsetMode = data.Length > 0 && data[0] == 1;
                var started = StartLocked(DeviceStartMode.Remote, null, out var reason);
                if(started)
                    AddEventLocked("协议", offsetMode ? "收到补偿启动命令" : "收到启动命令");
                else
                    AddEventLocked("协议", $"启动拒绝：{reason}");
                return SendAckLocked(address, started ? (byte)0 : (byte)0xFF, started ? "已启动" : reason);
            }

            case 0x0F01:
            {
                var stopped = StopLocked("收到停止命令");
                return SendAckLocked(address, 0, stopped ? "测试已停止" : "设备处于空闲状态");
            }

            case 0x0F5A:
                AddEventLocked("协议", "远程选中命令");
                return SendAckLocked(address, 0, "已选中");

            case 0x0FC3:
                if(data.Length > 0)
                    Parameters.StartLock = data[0] != 0;
                return SendAckLocked(address, 0, Parameters.StartLock ? "启动锁定" : "启动锁已解除");

            default:
                return new ProtocolResult
                {
                    IsValid = true,
                    Answered = false,
                    Description = general + "；模拟器未定义该命令的应答"
                };
        }
    }

    private ProtocolResult LoadSystemParametersLocked(byte[] data)
    {
        if(data.Length < 3)
            return SendAckLocked(0x5A1A, 0xFF, "5A1A 数据不足 3 字节");

        _applyingProtocolParameters = true;
        try
        {
            var p1 = data[0];
            var p2 = data[1];
            var p3 = data[2];
            Parameters.CapOptim = (p1 & 0x01) != 0;
            Parameters.GfiSwitch = (p1 & 0x02) != 0;
            Parameters.PidMode = (p1 & 0x04) != 0;
            Parameters.VoltageRangeCode = (p1 >> 3) & 0x07;
            Parameters.AcwCurrentRangeCode = (p1 >> 6) & 0x03;
            Parameters.GbCurrentRangeCode = (p2 >> 6) & 0x03;
            Parameters.ContinueOnNg = (p3 & 0x01) != 0;
            Parameters.PlcOutput = (p3 & 0x20) != 0;
            Parameters.StartLock = (p3 & 0x40) != 0;
            Parameters.Printer = (p3 & 0x80) != 0;
            if((p3 & 0x10) != 0)
                Parameters.StartMode |= DeviceStartMode.PLC;
            else
                Parameters.StartMode &= ~DeviceStartMode.PLC;
        }
        finally
        {
            _applyingProtocolParameters = false;
        }

        var description = "加载系统参数成功：" +
            $"电压量程 {Parameters.VoltageRangeCode}，ACW 档位 {Parameters.AcwCurrentRangeCode}，" +
            $"GB 档位 {Parameters.GbCurrentRangeCode}，启动方式 {Parameters.StartMode}，" +
            $"NG 继续={Parameters.ContinueOnNg}，启动锁={Parameters.StartLock}";
        _lastReceiveDescription = description;
        AddEventLocked("参数", description);
        return SendAckLocked(0x5A1A, 0, description);
    }

    private ProtocolResult LoadTestStepLocked(byte[] data, string general)
    {
        // data[0]=步号，data[1..2]=大端 TestType/标志，para6 起对应 data[5]。
        if(data.Length < 15)
            return SendAckLocked(0x5A18, 0xFF, "5A18 测试参数不足，至少需要 15 字节 data");

        var index = data[0];
        var rawType = data[1] & 0x0F;
        var kind = Enum.IsDefined(typeof(DeviceTestKind), rawType)
            ? (DeviceTestKind)rawType
            : Parameters.TestKind;
        var rate10Voltage = kind is DeviceTestKind.LC or DeviceTestKind.PW or DeviceTestKind.ST;
        var voltage = ReadU16(data, 5) / (rate10Voltage ? 10.0 : 1.0);
        var upperRaw = ReadU24(data, 7);
        var lowerRaw = ReadU24(data, 10);
        var hold = ReadU16(data, 13) / 10.0;

        var config = new StepConfiguration
        {
            Index = index,
            Kind = kind,
            VoltageVolts = voltage,
            HoldSeconds = hold,
            RampUpSeconds = ReadU16(data, 15) / 10.0,
            RampDownSeconds = ReadU16(data, 17) / 10.0,
            FrequencyHz = Parameters.FrequencyHz,
            CurrentRange = Parameters.CurrentRange,
            VoltageUpperVolts = Parameters.VoltageUpperVolts,
            VoltageLowerVolts = Parameters.VoltageLowerVolts
        };

        switch(kind)
        {
            case DeviceTestKind.ACW:
                // ACW 电流上限 0.01mA、下限 0.001mA；页面统一为 mA。
                config.CurrentUpperMilliamps = upperRaw / 100.0;
                config.CurrentLowerMilliamps = lowerRaw / 1000.0;
                config.FrequencyHz = (data[2] & 0x20) != 0 ? 50 : 60;
                break;
            case DeviceTestKind.DCW:
                // DCW 上限原始单位 1uA、下限 0.1uA；这里换算为 mA。
                config.CurrentUpperMilliamps = upperRaw / 1000.0;
                config.CurrentLowerMilliamps = lowerRaw / 10000.0;
                if(data.Length > 25)
                    config.CurrentRange = data[25] & 0x07;
                break;
            case DeviceTestKind.IR:
                // IR 的上下限是电阻而不是电流；保留原始值供说明，测量电流使用全局负载。
                config.CurrentUpperMilliamps = Parameters.CurrentUpperMilliamps;
                config.CurrentLowerMilliamps = Parameters.CurrentLowerMilliamps;
                config.ResistanceUpperMegaohms = upperRaw / 1000.0;
                config.ResistanceLowerMegaohms = lowerRaw / 1000.0;
                if(data.Length > 25)
                    config.CurrentRange = data[25] & 0x07;
                break;
            case DeviceTestKind.GB:
                config.CurrentUpperMilliamps = upperRaw / 10.0;
                config.CurrentLowerMilliamps = lowerRaw / 10.0;
                break;
            case DeviceTestKind.ST:
                config.CurrentUpperMilliamps = upperRaw / 100.0 * 1000.0; // A -> mA
                config.CurrentLowerMilliamps = lowerRaw / 100.0 * 1000.0;
                if(data.Length > 23)
                    config.CurrentRange = data[23] & 0x03;
                if(data.Length >= 27)
                    config.FrequencyHz = ReadU16(data, 25);
                break;
            case DeviceTestKind.PW:
                // PW 的 para8/11 是功率上下限；para16/18 才是电流上下限（0.01A）。
                config.PowerUpperWatts = upperRaw / 10.0;
                config.PowerLowerWatts = lowerRaw / 10.0;
                if(data.Length >= 18)
                    config.CurrentUpperMilliamps = ReadU16(data, 15) / 100.0 * 1000.0;
                if(data.Length >= 20)
                    config.CurrentLowerMilliamps = ReadU16(data, 17) / 100.0 * 1000.0;
                if(data.Length >= 25)
                    config.CurrentRange = (ReadU16(data, 23) >> 5) & 0x03;
                if(data.Length >= 27)
                    config.FrequencyHz = ReadU16(data, 25);
                break;
            case DeviceTestKind.LC:
                // LC 电流倍率随单位变化，演示按常用 0.1uA 换算为 mA。
                config.CurrentUpperMilliamps = upperRaw / 10000.0;
                config.CurrentLowerMilliamps = lowerRaw / 10000.0;
                if(data.Length >= 17)
                    config.FrequencyHz = ReadU16(data, 15);
                break;
            default:
                config.CurrentUpperMilliamps = upperRaw;
                config.CurrentLowerMilliamps = lowerRaw;
                break;
        }

        _downloadedSteps[index] = config;
        _applyingProtocolParameters = true;
        try
        {
            Parameters.TestKind = kind;
            Parameters.OutputVoltageVolts = voltage;
            Parameters.CurrentUpperMilliamps = config.CurrentUpperMilliamps;
            Parameters.CurrentLowerMilliamps = config.CurrentLowerMilliamps;
            Parameters.TestTimeSeconds = hold;
            Parameters.RampUpSeconds = config.RampUpSeconds;
            Parameters.RampDownSeconds = config.RampDownSeconds;
            Parameters.FrequencyHz = config.FrequencyHz;
            Parameters.CurrentRange = config.CurrentRange;
            if(index >= Parameters.StepCount)
                Parameters.StepCount = Math.Clamp(index + 1, 1, 20);
        }
        finally
        {
            _applyingProtocolParameters = false;
        }

        var description = $"{general}；步号={index}，类型={kind}，电压={voltage:0.###}V，" +
            $"电流上限={config.CurrentUpperMilliamps:0.###}mA，下限={config.CurrentLowerMilliamps:0.###}mA，" +
            $"时间={hold:0.###}s，频率={config.FrequencyHz:0.###}Hz，档位={config.CurrentRange}";
        _lastReceiveDescription = description;
        AddEventLocked("参数", $"步骤 {index} 参数已下载：{kind}，{voltage:0.###}V，{hold:0.###}s", index);
        return SendAckLocked(0x5A18, 0, description);
    }

    private ProtocolResult QueryStepLocked(byte[] data)
    {
        if(AutoAdvance && _run?.State == DeviceRunState.Running)
        {
            var now = DateTimeOffset.UtcNow;
            var elapsed = Math.Max(0, (now - _run.LastAdvanceAt).TotalSeconds);
            _run.LastAdvanceAt = now;
            if(elapsed > 0)
                AdvanceLocked(elapsed);
        }

        var index = data.Length > 0 ? data[0] : (_run?.CurrentIndex ?? 0);
        StepRuntime? step = null;
        _run?.Steps.ForEach(s =>
        {
            if(s.Config.Index == index)
                step = s;
        });

        if(step is null)
        {
            var fallback = _downloadedSteps.TryGetValue(index, out var config)
                ? config.Clone()
                : StepConfiguration.FromParameters(index, Parameters);
            step = new StepRuntime { Config = fallback, Order = index + 1 };
        }

        var runtime = step!;
        var isCurrent = _run is not null && _run.CurrentIndex >= 0 &&
            _run.CurrentIndex < _run.Steps.Count && ReferenceEquals(_run.Steps[_run.CurrentIndex], runtime);
        var status = runtime.Status;
        if(!runtime.Finalized && isCurrent && _run?.State == DeviceRunState.Running)
            status = DeviceStepStatus.Testing;
        else if(!runtime.Finalized && _run?.State == DeviceRunState.Stopped)
            status = DeviceStepStatus.Stop;

        var elapsedSeconds = runtime.Elapsed;
        var main = FormatMain(runtime);
        var sub = FormatSub(runtime);
        var fields = new[]
        {
            index.ToString(CultureInfo.InvariantCulture),
            ((int)runtime.Config.Kind).ToString(CultureInfo.InvariantCulture),
            ((int)status).ToString(CultureInfo.InvariantCulture),
            ((int)runtime.SubStatus).ToString(CultureInfo.InvariantCulture),
            elapsedSeconds.ToString("0.0", CultureInfo.InvariantCulture),
            main,
            sub,
            runtime.Voltage.ToString("0.0", CultureInfo.InvariantCulture),
            runtime.PowerFactor.ToString("0.000", CultureInfo.InvariantCulture),
            Parameters.TemperatureCelsius.ToString("0.0", CultureInfo.InvariantCulture),
            runtime.Config.CurrentRange.ToString(CultureInfo.InvariantCulture),
            runtime.Config.FrequencyHz.ToString("0.###", CultureInfo.InvariantCulture)
        };
        var ascii = Encoding.ASCII.GetBytes(string.Join(",", fields) + "\r\n");
        var description = $"ASCII 结果应答：步号={index}，状态={status}，时间={elapsedSeconds:0.0}s，" +
            $"主值={main}，次值={sub}，温度={Parameters.TemperatureCelsius:0.#}℃";
        return SendBytesLocked(ascii, description);
    }

    private ProtocolResult SendAckLocked(ushort address, byte status, string description)
    {
        var frame = HitekFrame.Create(address, new[] { status }, 0x83);
        return SendFrameLocked(frame, description);
    }

    private ProtocolResult SendFrameLocked(HitekFrame frame, string description)
        => SendBytesLocked(frame.Raw, description);

    private ProtocolResult SendBytesLocked(byte[] response, string description)
    {
        RecordTrafficLocked(ProtocolDirection.Sent, response, description, true);
        return new ProtocolResult
        {
            IsValid = true,
            Answered = true,
            Response = response.ToArray(),
            Description = description
        };
    }

    private void RecordTrafficLocked(ProtocolDirection direction, byte[] data, string description, bool valid)
    {
        var hex = ProtocolHex.Format(data);
        var trace = new ProtocolTrace
        {
            Direction = direction,
            Data = data.ToArray(),
            Hex = hex,
            Description = description,
            IsValid = valid
        };
        _traffic.Add(trace);
        if(_traffic.Count > 50)
            _traffic.RemoveRange(0, _traffic.Count - 50);

        if(direction == ProtocolDirection.Received)
        {
            _lastReceivedHex = hex;
            _lastReceiveDescription = description;
        }
        else
        {
            _lastSentHex = hex;
            _lastSendDescription = description;
        }
    }

    private static ProtocolTrace CloneTrace(ProtocolTrace trace) => trace with
    {
        Data = trace.Data.ToArray()
    };

    private void AddEventLocked(string category, string message, int? stepIndex = null)
    {
        _events.Add(new DeviceEventRecord
        {
            Category = category,
            Message = message,
            StepIndex = stepIndex
        });
        if(_events.Count > 100)
            _events.RemoveRange(0, _events.Count - 100);
    }

    private void OnParameterChanged(string propertyName)
    {
        if(_applyingProtocolParameters)
            return;

        lock(_sync)
        {
            if(propertyName == nameof(DeviceParameters.StepCount))
                _downloadedSteps.Clear();

            if(_run is not null)
            {
                foreach(var step in _run.Steps)
                    ApplyParameterToStep(step.Config, propertyName);
            }
            foreach(var config in _downloadedSteps.Values)
                ApplyParameterToStep(config, propertyName);
        }
        EmitChanged(propertyName, "Parameter");
    }

    private void ApplyParameterToStep(StepConfiguration config, string propertyName)
    {
        // 页面全局表单是当前步骤的实时设定；协议批量回填期间不会进入这里。
        var p = Parameters;
        switch(propertyName)
        {
            case nameof(DeviceParameters.OutputVoltageVolts):
                config.VoltageVolts = p.OutputVoltageVolts;
                break;
            case nameof(DeviceParameters.VoltageUpperVolts):
                config.VoltageUpperVolts = p.VoltageUpperVolts;
                break;
            case nameof(DeviceParameters.VoltageLowerVolts):
                config.VoltageLowerVolts = p.VoltageLowerVolts;
                break;
            case nameof(DeviceParameters.CurrentUpperMilliamps):
                config.CurrentUpperMilliamps = p.CurrentUpperMilliamps;
                break;
            case nameof(DeviceParameters.CurrentLowerMilliamps):
                config.CurrentLowerMilliamps = p.CurrentLowerMilliamps;
                break;
            case nameof(DeviceParameters.TestTimeSeconds):
                config.HoldSeconds = p.TestTimeSeconds;
                break;
            case nameof(DeviceParameters.RampUpSeconds):
                config.RampUpSeconds = p.RampUpSeconds;
                break;
            case nameof(DeviceParameters.RampDownSeconds):
                config.RampDownSeconds = p.RampDownSeconds;
                break;
            case nameof(DeviceParameters.FrequencyHz):
                config.FrequencyHz = p.FrequencyHz;
                break;
            case nameof(DeviceParameters.CurrentRange):
                config.CurrentRange = p.CurrentRange;
                break;
            case nameof(DeviceParameters.TestKind):
                config.Kind = p.TestKind;
                break;
        }
    }

    private void OnTimer(object? state)
    {
        if(!AutoAdvance || _disposed)
            return;
        try
        {
            Tick();
        }
        catch(ObjectDisposedException)
        {
            // 设备释放与定时器回调竞争时忽略。
        }
    }

    private void EmitChanged(string? propertyName, string changeKind)
    {
        DeviceSnapshot snapshot;
        lock(_sync)
        {
            Snapshot = BuildSnapshotLocked();
            snapshot = Snapshot;
        }
        Changed?.Invoke(this, new DeviceChangedEventArgs(snapshot, propertyName, changeKind));
    }

    private DeviceSnapshot BuildSnapshotLocked()
    {
        var run = BuildRunLocked();
        return new DeviceSnapshot
        {
            Id = Id,
            Name = Name,
            Model = Model,
            Version = Version,
            DeviceCode = DeviceCode,
            Baudrate = Baudrate,
            Online = _online,
            IsChecked = _selfCheckState switch
            {
                DeviceSelfCheckState.Passed => true,
                DeviceSelfCheckState.Failed => false,
                _ => null
            },
            SelfCheck = _selfCheckState,
            SelfCheckMessage = _selfCheckMessage,
            LastSelfCheckAt = _lastSelfCheckAt,
            RunState = _run?.State ?? DeviceRunState.Idle,
            IsRunning = _run?.State == DeviceRunState.Running,
            Progress = run?.Progress ?? 0,
            CurrentVoltage = _currentVoltage,
            CurrentMilliamps = _currentMilliamps,
            CurrentTemperature = Parameters.TemperatureCelsius,
            LastError = _lastError,
            LastReceivedHex = _lastReceivedHex,
            LastSentHex = _lastSentHex,
            LastReceiveDescription = _lastReceiveDescription,
            LastSendDescription = _lastSendDescription,
            Parameters = Parameters.Clone(),
            Run = run,
            Statistics = _statistics,
            RecentTraffic = _traffic.Select(CloneTrace).ToArray(),
            RecentEvents = _events.ToArray()
        };
    }

    private TestRunSnapshot? BuildRunLocked()
    {
        if(_run is null)
            return null;

        var total = _run.Steps.Count;
        var current = _run.CurrentIndex >= 0 && _run.CurrentIndex < total ? _run.Steps[_run.CurrentIndex] : null;
        var completedFraction = _run.Steps.Sum(GetStepFraction);
        var progress = total == 0 ? 0 : Math.Clamp(completedFraction / total * 100, 0, 100);
        var passed = _run.Steps.Count(s => s.Finalized && s.Status == DeviceStepStatus.OK);
        var failed = _run.Steps.Count(s => s.Finalized && s.Status != DeviceStepStatus.OK && s.Status != DeviceStepStatus.Stop);
        var aborted = _run.Steps.Count(s => s.Finalized && s.Status == DeviceStepStatus.Stop);
        var state = _run.State;
        var result = state switch
        {
            DeviceRunState.Running => "测试中",
            DeviceRunState.Stopped => "已停止",
            DeviceRunState.Faulted => "故障",
            DeviceRunState.Completed when failed > 0 => "NG",
            DeviceRunState.Completed when aborted > 0 => "中止",
            DeviceRunState.Completed => "OK",
            _ => "空闲"
        };
        var elapsed = _run.Elapsed;

        return new TestRunSnapshot
        {
            RunId = _run.RunId,
            RunNumber = _run.RunNumber,
            State = state,
            IsRunning = state == DeviceRunState.Running,
            CurrentStepIndex = _run.CurrentIndex,
            CurrentStepOrder = Math.Min(_run.CurrentIndex + 1, total),
            TotalSteps = total,
            Progress = Math.Round(progress, 1),
            ElapsedSeconds = Math.Round(elapsed, 1),
            PassedSteps = passed,
            FailedSteps = failed,
            AbortedSteps = aborted,
            Result = result,
            Message = _run.Message,
            StartedAt = _run.StartedAt,
            EndedAt = _run.EndedAt,
            Steps = _run.Steps.Select(step => BuildStepSnapshot(
                step,
                ReferenceEquals(step, current) && state == DeviceRunState.Running)).ToArray()
        };
    }

    private static TestStepSnapshot BuildStepSnapshot(StepRuntime step, bool isActive)
    {
        var config = step.Config;
        var hold = config.HoldSeconds <= 0 ? 1 : config.HoldSeconds;
        var duration = Math.Max(0.05, config.RampUpSeconds + hold + config.RampDownSeconds);
        return new TestStepSnapshot
        {
            Index = config.Index,
            Order = step.Order,
            TestType = config.Kind,
            Name = config.Kind.ToString(),
            Status = step.Status,
            SubStatus = step.SubStatus,
            IsActive = isActive,
            IsCompleted = step.Finalized,
            IsPassed = step.Finalized && step.Status == DeviceStepStatus.OK,
            Progress = Math.Round(GetStepFraction(step) * 100, 1),
            ElapsedSeconds = Math.Round(step.Elapsed, 1),
            DurationSeconds = Math.Round(duration, 1),
            Voltage = Math.Round(step.Voltage, 3),
            CurrentMilliamps = Math.Round(step.CurrentMilliamps, 6),
            ResistanceMegaohms = Math.Round(step.ResistanceMegaohms, 6),
            PowerWatts = Math.Round(step.PowerWatts, 3),
            PowerFactor = Math.Round(step.PowerFactor, 3),
            FrequencyHz = config.FrequencyHz,
            CurrentRange = config.CurrentRange,
            RangeName = GetRangeName(config.CurrentRange),
            TemperatureCelsius = step.TemperatureCelsius,
            MainReading = FormatMain(step),
            SubReading = FormatSub(step),
            Message = step.Finalized ? step.Status.ToString() : step.SubStatus.ToString(),
            StartedAt = step.StartedAt,
            CompletedAt = step.CompletedAt
        };
    }

    private static double GetStepFraction(StepRuntime step)
    {
        if(step.Finalized && step.Status != DeviceStepStatus.Stop)
            return 1;
        var hold = step.Config.HoldSeconds <= 0 ? 1 : step.Config.HoldSeconds;
        var duration = Math.Max(0.05, step.Config.RampUpSeconds + hold + step.Config.RampDownSeconds);
        return Math.Clamp(step.Elapsed / duration, 0, 1);
    }

    private static string GetRangeName(int range) => range switch
    {
        1 => "20 mA",
        2 => "4 mA",
        3 => "400 uA",
        4 => "30 uA",
        5 => "3 uA",
        6 => "300 nA",
        _ => "自动"
    };

    private static string FormatMain(StepRuntime step)
    {
        return step.Config.Kind == DeviceTestKind.PW
            ? $"{step.PowerWatts.ToString("0.0", CultureInfo.InvariantCulture)}W"
            : $"{step.Voltage.ToString("0.0", CultureInfo.InvariantCulture)}V";
    }

    private static string FormatSub(StepRuntime step)
    {
        return step.Config.Kind switch
        {
            DeviceTestKind.DCW => $"{(step.CurrentMilliamps * 1000).ToString("0.0", CultureInfo.InvariantCulture)}uA",
            DeviceTestKind.IR => $"{step.ResistanceMegaohms.ToString("0.###", CultureInfo.InvariantCulture)}M",
            DeviceTestKind.GB => $"{(step.ResistanceMegaohms * 1000).ToString("0.###", CultureInfo.InvariantCulture)}m",
            DeviceTestKind.PW or DeviceTestKind.ST =>
                $"{(step.CurrentMilliamps / 1000).ToString("0.000", CultureInfo.InvariantCulture)}A",
            _ => $"{step.CurrentMilliamps.ToString("0.000", CultureInfo.InvariantCulture)}mA"
        };
    }

    private static ushort ReadU16(byte[] data, int offset)
        => (ushort)((data[offset] << 8) | data[offset + 1]);

    private static uint ReadU24(byte[] data, int offset)
        => (uint)((data[offset] << 16) | (data[offset + 1] << 8) | data[offset + 2]);

    private sealed class RunSession
    {
        public Guid RunId { get; init; }
        public int RunNumber { get; init; }
        public DeviceRunState State { get; set; } = DeviceRunState.Running;
        public int CurrentIndex { get; set; }
        public double Elapsed { get; set; }
        public DateTimeOffset StartedAt { get; init; }
        public DateTimeOffset? EndedAt { get; set; }
        public DateTimeOffset LastAdvanceAt { get; set; }
        public string Message { get; set; } = string.Empty;
        public List<StepRuntime> Steps { get; } = new();
    }

    private sealed class StepRuntime
    {
        public StepConfiguration Config { get; init; } = new();
        public int Order { get; init; }
        public double Elapsed { get; set; }
        public bool Finalized { get; set; }
        public DeviceStepStatus Status { get; set; } = DeviceStepStatus.Waiting;
        public DeviceSubStatus SubStatus { get; set; } = DeviceSubStatus.None;
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? CompletedAt { get; set; }
        public double Voltage { get; set; }
        public double CurrentMilliamps { get; set; }
        public double ResistanceMegaohms { get; set; }
        public double PowerWatts { get; set; }
        public double PowerFactor { get; set; } = 0.95;
        public double FrequencyHz { get; set; }
        public double TemperatureCelsius { get; set; } = 25;
    }

    private sealed class StepConfiguration
    {
        public int Index { get; init; }
        public DeviceTestKind Kind { get; set; } = DeviceTestKind.ACW;
        public double VoltageVolts { get; set; } = 1000;
        public double VoltageUpperVolts { get; set; }
        public double VoltageLowerVolts { get; set; }
        public double CurrentUpperMilliamps { get; set; } = 20;
        public double CurrentLowerMilliamps { get; set; }
        public double ResistanceUpperMegaohms { get; set; }
        public double ResistanceLowerMegaohms { get; set; }
        public double PowerUpperWatts { get; set; }
        public double PowerLowerWatts { get; set; }
        public double HoldSeconds { get; set; } = 1.5;
        public double RampUpSeconds { get; set; } = 0.2;
        public double RampDownSeconds { get; set; } = 0.2;
        public double FrequencyHz { get; set; } = 50;
        public int CurrentRange { get; set; }

        public static StepConfiguration FromParameters(int index, DeviceParameters p) => new()
        {
            Index = index,
            Kind = p.TestKind,
            VoltageVolts = p.OutputVoltageVolts,
            VoltageUpperVolts = p.VoltageUpperVolts,
            VoltageLowerVolts = p.VoltageLowerVolts,
            CurrentUpperMilliamps = p.CurrentUpperMilliamps,
            CurrentLowerMilliamps = p.CurrentLowerMilliamps,
            HoldSeconds = p.TestTimeSeconds,
            RampUpSeconds = p.RampUpSeconds,
            RampDownSeconds = p.RampDownSeconds,
            FrequencyHz = p.FrequencyHz,
            CurrentRange = p.CurrentRange
        };

        public StepConfiguration Clone() => (StepConfiguration)MemberwiseClone();
    }
}
