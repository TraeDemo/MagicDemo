using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Magic.Demo.Devices;

/// <summary>
/// 可直接用于 Blazor 表单绑定的设备参数。所有数值都会限制在安全的演示范围内；
/// 属性变化同时触发 <see cref="INotifyPropertyChanged.PropertyChanged"/> 和内部 Changed。
/// </summary>
public sealed class DeviceParameters : INotifyPropertyChanged
{
    private readonly object _gate = new();
    private double _outputVoltageVolts = 1000;
    private double _voltageUpperVolts;
    private double _voltageLowerVolts;
    private double _currentUpperMilliamps = 20;
    private double _currentLowerMilliamps;
    private double _testTimeSeconds = 1.5;
    private double _rampUpSeconds = 0.2;
    private double _rampDownSeconds = 0.2;
    private double _frequencyHz = 50;
    private int _currentRange;
    private double _temperatureCelsius = 26;
    private DeviceStartMode _startMode = DeviceStartMode.Interface | DeviceStartMode.Remote;
    private DeviceTestKind _testKind = DeviceTestKind.ACW;
    private int _stepCount = 3;
    private double _loadFactorPercent = 55;
    private double _noisePercent = 1.5;
    private double _ngRatePercent;
    private SimulationResultMode _resultMode = SimulationResultMode.Normal;
    private bool _startLock;
    private bool _forceSelfCheckFailure;
    private bool _continueOnNg = true;
    private bool _capOptim;
    private bool _gfiSwitch;
    private bool _pidMode;
    private bool _plcOutput;
    private bool _printer;
    private int _voltageRangeCode;
    private int _acwCurrentRangeCode = 1;
    private int _gbCurrentRangeCode;

    /// <summary>输出电压设定，单位 V。</summary>
    public double OutputVoltageVolts
    {
        get => _outputVoltageVolts;
        set => SetDouble(ref _outputVoltageVolts, value, 0, 20000);
    }

    /// <summary>电压上限，单位 V；0 表示不检查上限。</summary>
    public double VoltageUpperVolts
    {
        get => _voltageUpperVolts;
        set => SetDouble(ref _voltageUpperVolts, value, 0, 20000);
    }

    /// <summary>电压下限，单位 V；0 表示不检查下限。</summary>
    public double VoltageLowerVolts
    {
        get => _voltageLowerVolts;
        set => SetDouble(ref _voltageLowerVolts, value, 0, 20000);
    }

    /// <summary>电流上限，统一以 mA 表示；0 表示关闭上限。</summary>
    public double CurrentUpperMilliamps
    {
        get => _currentUpperMilliamps;
        set => SetDouble(ref _currentUpperMilliamps, value, 0, 100000);
    }

    /// <summary>电流下限，统一以 mA 表示；0 表示关闭下限。</summary>
    public double CurrentLowerMilliamps
    {
        get => _currentLowerMilliamps;
        set => SetDouble(ref _currentLowerMilliamps, value, 0, 100000);
    }

    /// <summary>测试保持时间，单位 s；0 在演示中按 1 s 推进，避免无限等待。</summary>
    public double TestTimeSeconds
    {
        get => _testTimeSeconds;
        set => SetDouble(ref _testTimeSeconds, value, 0, 999.9);
    }

    /// <summary>缓升时间，单位 s。</summary>
    public double RampUpSeconds
    {
        get => _rampUpSeconds;
        set => SetDouble(ref _rampUpSeconds, value, 0, 999.9);
    }

    /// <summary>缓降时间，单位 s。</summary>
    public double RampDownSeconds
    {
        get => _rampDownSeconds;
        set => SetDouble(ref _rampDownSeconds, value, 0, 999.9);
    }

    /// <summary>输出频率，单位 Hz；0 可表示 DC/关闭频率。</summary>
    public double FrequencyHz
    {
        get => _frequencyHz;
        set => SetDouble(ref _frequencyHz, value, 0, 400);
    }

    /// <summary>电流量程/档位：0=Auto，1=20mA，2=4mA，3=400uA，4=30uA，5=3uA，6=300nA。</summary>
    public int CurrentRange
    {
        get => _currentRange;
        set
        {
            if(SetField(ref _currentRange, Math.Clamp(value, 0, 6)))
                OnPropertyChanged(nameof(RangeName));
        }
    }

    /// <summary>档位显示名称。</summary>
    public string RangeName => CurrentRange switch
    {
        1 => "20 mA",
        2 => "4 mA",
        3 => "400 uA",
        4 => "30 uA",
        5 => "3 uA",
        6 => "300 nA",
        _ => "自动"
    };

    /// <summary>设备模拟温度，单位 ℃；达到 85 ℃时自检失败。</summary>
    public double TemperatureCelsius
    {
        get => _temperatureCelsius;
        set => SetDouble(ref _temperatureCelsius, value, -40, 150);
    }

    /// <summary>允许的启动方式。</summary>
    public DeviceStartMode StartMode
    {
        get => _startMode;
        set => SetField(ref _startMode, value);
    }

    /// <summary>未收到具体测试帧时使用的测试类型。</summary>
    public DeviceTestKind TestKind
    {
        get => _testKind;
        set => SetField(ref _testKind, value);
    }

    /// <summary>一次运行的测试步数量，范围 1～20。</summary>
    public int StepCount
    {
        get => _stepCount;
        set => SetField(ref _stepCount, Math.Clamp(value, 1, 20));
    }

    /// <summary>模拟负载占电流上限的百分比，直接影响实测电流。</summary>
    public double LoadFactorPercent
    {
        get => _loadFactorPercent;
        set => SetDouble(ref _loadFactorPercent, value, 1, 120);
    }

    /// <summary>随机测量噪声百分比。</summary>
    public double NoisePercent
    {
        get => _noisePercent;
        set => SetDouble(ref _noisePercent, value, 0, 20);
    }

    /// <summary>Normal 模式下每一步随机 NG 的百分比，默认 0。</summary>
    public double NgRatePercent
    {
        get => _ngRatePercent;
        set => SetDouble(ref _ngRatePercent, value, 0, 100);
    }

    /// <summary>结果模拟模式，可强制 OK、NG 或指定故障。</summary>
    public SimulationResultMode ResultMode
    {
        get => _resultMode;
        set => SetField(ref _resultMode, value);
    }

    /// <summary>启动锁定；置位后远程/界面启动会被拒绝。</summary>
    public bool StartLock
    {
        get => _startLock;
        set => SetField(ref _startLock, value);
    }

    /// <summary>用于演示自检失败，不影响在线状态。</summary>
    public bool ForceSelfCheckFailure
    {
        get => _forceSelfCheckFailure;
        set => SetField(ref _forceSelfCheckFailure, value);
    }

    /// <summary>NG 后继续后续步骤；对应 5A1A 的 NGHandle 位。</summary>
    public bool ContinueOnNg
    {
        get => _continueOnNg;
        set => SetField(ref _continueOnNg, value);
    }

    public bool CapOptim
    {
        get => _capOptim;
        set => SetField(ref _capOptim, value);
    }

    public bool GfiSwitch
    {
        get => _gfiSwitch;
        set => SetField(ref _gfiSwitch, value);
    }

    public bool PidMode
    {
        get => _pidMode;
        set => SetField(ref _pidMode, value);
    }

    public bool PlcOutput
    {
        get => _plcOutput;
        set => SetField(ref _plcOutput, value);
    }

    public bool Printer
    {
        get => _printer;
        set => SetField(ref _printer, value);
    }

    /// <summary>电压量程代码：0=5000V，1=8000V，2=10000V，3=15000V，4=20000V。</summary>
    public int VoltageRangeCode
    {
        get => _voltageRangeCode;
        set => SetField(ref _voltageRangeCode, Math.Clamp(value, 0, 4));
    }

    /// <summary>交流电压/电流档位代码，来自 5A1A para1。</summary>
    public int AcwCurrentRangeCode
    {
        get => _acwCurrentRangeCode;
        set => SetField(ref _acwCurrentRangeCode, Math.Clamp(value, 0, 3));
    }

    /// <summary>接地电流档位代码，来自 5A1A para2。</summary>
    public int GbCurrentRangeCode
    {
        get => _gbCurrentRangeCode;
        set => SetField(ref _gbCurrentRangeCode, Math.Clamp(value, 0, 3));
    }

    /// <summary>检查上下限是否合理。0 表示关闭下限/上限，不参与比较。</summary>
    public IReadOnlyList<string> Validate()
    {
        lock(_gate)
        {
            var errors = new List<string>();
            if(CurrentUpperMilliamps > 0 && CurrentLowerMilliamps > CurrentUpperMilliamps)
                errors.Add("电流下限不能大于电流上限。");
            if(VoltageUpperVolts > 0 && VoltageLowerVolts > VoltageUpperVolts)
                errors.Add("电压下限不能大于电压上限。");
            // 输出设定高于/低于电压限值属于测试判定场景，应允许启动并产生 OverMax/OverMin，
            // 只有上下限自身倒置才视为无效配置。
            return errors;
        }
    }

    /// <summary>创建与原对象完全独立的参数副本。</summary>
    public DeviceParameters Clone()
    {
        lock(_gate)
        {
            return new DeviceParameters
            {
        _outputVoltageVolts = _outputVoltageVolts,
        _voltageUpperVolts = _voltageUpperVolts,
        _voltageLowerVolts = _voltageLowerVolts,
        _currentUpperMilliamps = _currentUpperMilliamps,
        _currentLowerMilliamps = _currentLowerMilliamps,
        _testTimeSeconds = _testTimeSeconds,
        _rampUpSeconds = _rampUpSeconds,
        _rampDownSeconds = _rampDownSeconds,
        _frequencyHz = _frequencyHz,
        _currentRange = _currentRange,
        _temperatureCelsius = _temperatureCelsius,
        _startMode = _startMode,
        _testKind = _testKind,
        _stepCount = _stepCount,
        _loadFactorPercent = _loadFactorPercent,
        _noisePercent = _noisePercent,
        _ngRatePercent = _ngRatePercent,
        _resultMode = _resultMode,
        _startLock = _startLock,
        _forceSelfCheckFailure = _forceSelfCheckFailure,
        _continueOnNg = _continueOnNg,
        _capOptim = _capOptim,
        _gfiSwitch = _gfiSwitch,
        _pidMode = _pidMode,
        _plcOutput = _plcOutput,
        _printer = _printer,
        _voltageRangeCode = _voltageRangeCode,
        _acwCurrentRangeCode = _acwCurrentRangeCode,
        _gbCurrentRangeCode = _gbCurrentRangeCode
            };
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>任一参数变化后触发，参数为属性名；Blazor 也可订阅此事件刷新。</summary>
    public event Action<string>? Changed;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        lock(_gate)
        {
            if(EqualityComparer<T>.Default.Equals(field, value))
                return false;
            field = value;
        }

        OnPropertyChanged(propertyName);
        if(propertyName is not null)
            Changed?.Invoke(propertyName);
        return true;
    }

    private void SetDouble(ref double field, double value, double min, double max, [CallerMemberName] string? propertyName = null)
    {
        if(double.IsNaN(value) || double.IsInfinity(value))
            value = min;
        value = Math.Clamp(value, min, max);
        SetField(ref field, value, propertyName);
    }
}
