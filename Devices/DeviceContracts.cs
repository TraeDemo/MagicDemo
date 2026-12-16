using System.Globalization;
using System.Text;

namespace Magic.Demo.Devices;

/// <summary>模拟设备型号。</summary>
public enum DeviceKind
{
    /// <summary>Hitek DEC3000 安规测试仪。</summary>
    DEC3000 = 0,

    /// <summary>M4010 信号/测试单元。</summary>
    M4010 = 1
}

/// <summary>测试类型，数值与上位机 5A18 帧的 TestType 一致。</summary>
public enum DeviceTestKind : byte
{
    ACW = 0x00,
    DCW = 0x01,
    IR = 0x02,
    OSC = 0x03,
    GB = 0x04,
    DGB = 0x05,
    LC = 0x06,
    PW = 0x07,
    ST = 0x08,
    Wait = 0x0D
}

/// <summary>启动方式，位值参考 Magic.Admin 的 StartMode。</summary>
[Flags]
public enum DeviceStartMode
{
    None = 0,
    Panel = 1 << 0,
    Button = 1 << 1,
    PLC = 1 << 2,
    Barcode = 1 << 8,
    Interface = 1 << 9,
    Remote = 1 << 10,
    Hardware = Panel | Button | PLC,
    Software = Barcode | Interface | Remote
}

/// <summary>设备测试运行状态。</summary>
public enum DeviceRunState
{
    Idle,
    Running,
    Completed,
    Stopped,
    Faulted
}

/// <summary>自检状态。</summary>
public enum DeviceSelfCheckState
{
    Unknown,
    Checking,
    Passed,
    Failed
}

/// <summary>结果模拟方式。Normal 会按 NgRate 随机产生少量 NG。</summary>
public enum SimulationResultMode
{
    Normal,
    AlwaysOk,
    AlwaysNg,
    OverMax,
    OverMin,
    ArcFault,
    HardwareFault,
    OpenCircuit
}

/// <summary>测试步状态，常用数值与 Magic.Models.TestItems.Hitek.StepStatus 保持一致。</summary>
public enum DeviceStepStatus
{
    Testing = 0,
    OK = 1,
    OverMax = 2,
    OverMin = 3,
    NgArc = 4,
    NgLeak = 5,
    NgHard = 6,
    NgOpenProtect = 7,
    TestGl = 8,
    TestGn = 9,
    NgLcLoadvoltOvermax = 10,
    NgLcLoadvoltOvermin = 11,
    NgLcMd = 12,
    NgLcCurrover = 13,
    NgLcOther = 14,
    NgPaVoltOvermax = 15,
    NgPaVoltOvermin = 16,
    NgPaCurrOvermax = 17,
    NgPaCurrOvermin = 18,
    NgPaPfOvermax = 19,
    NgPaPfOvermin = 20,
    TestPhl = 21,
    TestPhn = 22,
    Waiting = 23,
    TestPreLn = 24,
    TestPreBute = 25,
    NgPreLn = 26,
    NgPreBute = 27,
    NgPreAll = 28,
    TestLcPhpl = 29,
    Stop = 30,
    NgOpen = 31,
    NgShort = 32,
    TestTctAbcn = 33,
    TestTctAbn = 34,
    TestTctBcn = 35,
    TestTctAcn = 36,
    TestTctA = 37,
    TestTctB = 38,
    TestTctC = 39,
    NoError = 40,
    OverCurrShort = 41,
    OverDebugAlarm = 42,
    OverLoadBreakdown = 43,
    GFI = 44,
    LeakBreakdown = 45,
    InnerpowerOverload = 46,
    InnerpowerOveradjust = 47,
    GbOverload = 48,
    RampjudueFail = 49,
    OverVoltage = 50
}

/// <summary>测试中的子阶段。</summary>
public enum DeviceSubStatus
{
    None = 0,
    RampUp = 1,
    JudgeDelay = 2,
    Test = 3,
    RampDown = 4,
    Discharge = 5
}

/// <summary>报文方向。</summary>
public enum ProtocolDirection
{
    Received,
    Sent
}

/// <summary>一次模拟运行中单个测试项的独立设定。</summary>
public sealed record DeviceStepConfiguration
{
    public DeviceTestKind Kind { get; init; } = DeviceTestKind.ACW;
    public double VoltageVolts { get; init; } = 1000;
    public double CurrentUpperMilliamps { get; init; } = 20;
    public double CurrentLowerMilliamps { get; init; }
    public double ResistanceUpperMegaohms { get; init; }
    public double ResistanceLowerMegaohms { get; init; }
    public double HoldSeconds { get; init; } = 1.5;
}

/// <summary>一步测试的实时或最终结果。</summary>
public sealed record TestStepSnapshot
{
    public int Index { get; init; }
    public int Order { get; init; }
    public DeviceTestKind TestType { get; init; }
    public string Name { get; init; } = string.Empty;
    public DeviceStepStatus Status { get; init; } = DeviceStepStatus.Waiting;
    public DeviceSubStatus SubStatus { get; init; }
    public bool IsActive { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsPassed { get; init; }
    public double Progress { get; init; }
    public double ElapsedSeconds { get; init; }
    public double DurationSeconds { get; init; }
    public double Voltage { get; init; }
    public double CurrentMilliamps { get; init; }
    public double ResistanceMegaohms { get; init; }
    public double PowerWatts { get; init; }
    public double PowerFactor { get; init; }
    public double FrequencyHz { get; init; }
    public int CurrentRange { get; init; }
    public string RangeName { get; init; } = "自动";
    public double TemperatureCelsius { get; init; }
    public string MainReading { get; init; } = "0";
    public string SubReading { get; init; } = "0";
    public string Message { get; init; } = "等待测试";
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
}

/// <summary>当前一次测试运行的汇总。</summary>
public sealed record TestRunSnapshot
{
    public Guid RunId { get; init; }
    public int RunNumber { get; init; }
    public DeviceRunState State { get; init; }
    public bool IsRunning { get; init; }
    public int CurrentStepIndex { get; init; } = -1;
    public int CurrentStepOrder { get; init; }
    public int TotalSteps { get; init; }
    public double Progress { get; init; }
    public double ElapsedSeconds { get; init; }
    public int PassedSteps { get; init; }
    public int FailedSteps { get; init; }
    public int AbortedSteps { get; init; }
    public string Result { get; init; } = "空闲";
    public string Message { get; init; } = string.Empty;
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public IReadOnlyList<TestStepSnapshot> Steps { get; init; } = Array.Empty<TestStepSnapshot>();
}

/// <summary>设备累计测试统计。</summary>
public sealed record TestStatistics
{
    public int Runs { get; init; }
    public int TotalSteps { get; init; }
    public int Passed { get; init; }
    public int Failed { get; init; }
    public int Aborted { get; init; }

    /// <summary>合格率；中止不计入合格率分母。</summary>
    public double PassRate => Passed + Failed == 0
        ? 0
        : Math.Round(100.0 * Passed / (Passed + Failed), 1);
}

/// <summary>设备运行事件。</summary>
public sealed record DeviceEventRecord
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public string Category { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public int? StepIndex { get; init; }
}

/// <summary>最近一条通信报文及其解析说明。</summary>
public sealed record ProtocolTrace
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public ProtocolDirection Direction { get; init; }
    public byte[] Data { get; init; } = Array.Empty<byte>();
    public string Hex { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsValid { get; init; } = true;
}

/// <summary>一帧 5A A5 协议数据。</summary>
public sealed class HitekFrame
{
    public const int HeaderLength = 6;
    public const int MaxFrameLength = 4096;

    private HitekFrame(byte[] raw)
    {
        Raw = raw;
        Command = raw[3];
        Address = (ushort)((raw[4] << 8) | raw[5]);
        Data = raw[6..];
    }

    public byte[] Raw { get; }
    public byte Command { get; }
    public ushort Address { get; }
    public byte[] Data { get; }
    public byte Length => Raw[2];
    public int TotalLength => Raw.Length;

    public static HitekFrame Create(ushort address, IEnumerable<byte>? data = null, byte command = 0x82)
    {
        var payload = data?.ToArray() ?? Array.Empty<byte>();
        if(payload.Length > 252)
            throw new ArgumentOutOfRangeException(nameof(data), "一帧最多包含 252 字节 data。");

        var raw = new byte[HeaderLength + payload.Length];
        raw[0] = 0x5A;
        raw[1] = 0xA5;
        raw[2] = checked((byte)(3 + payload.Length));
        raw[3] = command;
        raw[4] = (byte)(address >> 8);
        raw[5] = (byte)address;
        payload.CopyTo(raw, HeaderLength);
        return new HitekFrame(raw);
    }

    /// <summary>尝试解析完整的一帧。数据不足时 consumed=0；帧头错误时 consumed=1。</summary>
    public static bool TryParse(
        ReadOnlySpan<byte> span,
        out HitekFrame? frame,
        out int consumed,
        out string error)
    {
        frame = null;
        consumed = 0;

        if(span.Length < 3)
        {
            error = "数据不足 3 字节，无法读取长度。";
            return false;
        }

        if(span[0] != 0x5A || span[1] != 0xA5)
        {
            consumed = 1;
            error = $"帧头错误，期望 5A A5，实际 {span[0]:X2} {span[1]:X2}。";
            return false;
        }

        var length = span[2];
        if(length < 3)
        {
            consumed = 3;
            error = $"非法长度 len={length}，len 至少为 3。";
            return false;
        }

        var total = length + 3;
        if(total > MaxFrameLength)
        {
            consumed = 3;
            error = $"帧长度 {total} 超过演示协议上限 {MaxFrameLength}。";
            return false;
        }

        if(span.Length < total)
        {
            error = $"数据不完整：需要 {total} 字节，当前 {span.Length} 字节。";
            return false;
        }

        frame = new HitekFrame(span[..total].ToArray());
        consumed = total;
        error = string.Empty;
        return true;
    }

    public string Describe() => Describe(Address, Data, Command);

    public static string Describe(ushort address, ReadOnlySpan<byte> data, byte command)
    {
        var direction = command == 0x83 ? "下位机应答" : "上位机命令";
        var name = address switch
        {
            0xF0E0 => "设备识别",
            0xF080 => "查询版本",
            0xF00A => "查询测试步结果",
            0xF090 => "设备自检（演示扩展）",
            0x5A1A => "加载系统/启动参数",
            0x5A18 => "加载测试步参数",
            0x0FEE => data.Length > 0 && data[0] == 1 ? "启动补偿测试" : "启动测试",
            0x0F01 => "停止测试",
            0x0F5A => "远程选中设备",
            0x0FC3 => "启动锁定",
            _ => "未知/保留命令"
        };

        var detail = address switch
        {
            0xF00A when data.Length > 0 => $"，步号={data[0]}",
            0x5A18 when data.Length >= 2 => $"，步号={data[0]}，类型=0x{data[1]:X2}",
            0x0FEE when data.Length > 0 => $"，模式={data[0]}",
            0xF090 when data.Length > 0 => $"，结果码={data[0]}",
            _ => string.Empty
        };

        return $"{direction} 0x{address:X4} {name}{detail}，data={data.Length} 字节";
    }
}

/// <summary>协议处理结果。ASCII 结果查询的 Response 可能不是 5A A5 帧。</summary>
public sealed record ProtocolResult
{
    public bool IsValid { get; init; }
    public bool Answered { get; init; }
    public byte[]? Response { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? Error { get; init; }
    public string ResponseHex => Response is null ? string.Empty : ProtocolHex.Format(Response);

    public static ProtocolResult Invalid(string error, string description) => new()
    {
        IsValid = false,
        Answered = false,
        Description = description,
        Error = error
    };
}

/// <summary>自检结果。</summary>
public sealed record SelfCheckResult
{
    public bool Passed { get; init; }
    public DeviceSelfCheckState State { get; init; }
    public string Message { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public double TemperatureCelsius { get; init; }
}

/// <summary>设备变更事件参数。</summary>
public sealed class DeviceChangedEventArgs : EventArgs
{
    public DeviceChangedEventArgs(DeviceSnapshot snapshot, string? propertyName = null, string changeKind = "State")
    {
        Snapshot = snapshot;
        PropertyName = propertyName;
        ChangeKind = changeKind;
    }

    public DeviceSnapshot Snapshot { get; }
    public string DeviceId => Snapshot.Id;
    public string? PropertyName { get; }
    public string ChangeKind { get; }
}

/// <summary>页面绑定用的设备完整状态快照。Parameters 是独立副本。</summary>
public sealed record DeviceSnapshot
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public byte DeviceCode { get; init; }
    public int Baudrate { get; init; }
    public bool Online { get; init; }
    public bool? IsChecked { get; init; }
    public DeviceSelfCheckState SelfCheck { get; init; }
    public string SelfCheckMessage { get; init; } = string.Empty;
    public DateTimeOffset? LastSelfCheckAt { get; init; }
    public DeviceRunState RunState { get; init; }
    public bool IsRunning { get; init; }
    public double Progress { get; init; }
    public double CurrentVoltage { get; init; }
    public double CurrentMilliamps { get; init; }
    public double CurrentTemperature { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastReceivedHex { get; init; } = string.Empty;
    public string LastSentHex { get; init; } = string.Empty;
    public string LastReceiveDescription { get; init; } = "尚未接收报文";
    public string LastSendDescription { get; init; } = "尚未发送报文";
    public DeviceParameters Parameters { get; init; } = new();
    public TestRunSnapshot? Run { get; init; }
    public TestStatistics Statistics { get; init; } = new();
    public IReadOnlyList<ProtocolTrace> RecentTraffic { get; init; } = Array.Empty<ProtocolTrace>();
    public IReadOnlyList<DeviceEventRecord> RecentEvents { get; init; } = Array.Empty<DeviceEventRecord>();

    public TestStepSnapshot? CurrentStep => Run?.Steps.FirstOrDefault(s => s.IsActive)
        ?? (Run?.CurrentStepIndex >= 0 ? Run.Steps.FirstOrDefault(s => s.Index == Run.CurrentStepIndex) : null);
}

/// <summary>十六进制与 ASCII 显示工具。</summary>
public static class ProtocolHex
{
    public static string Format(ReadOnlySpan<byte> data)
    {
        if(data.IsEmpty)
            return string.Empty;

        var builder = new StringBuilder(data.Length * 3 - 1);
        for(var i = 0; i < data.Length; i++)
        {
            if(i > 0)
                builder.Append(' ');
            builder.Append(data[i].ToString("X2", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    public static string ToAscii(ReadOnlySpan<byte> data)
    {
        var text = Encoding.ASCII.GetString(data).Replace("\r", "\\r").Replace("\n", "\\n");
        return text;
    }
}
