namespace Magic.Demo.Devices;

/// <summary>
/// DEC3000 与 M4010 双设备内存模拟服务。可注册为 Blazor 单例：
/// <c>builder.Services.AddSingleton&lt;DeviceSimulationService&gt;();</c>。
/// 本类不修改 Program.cs，也不访问串口、网络或文件。
/// </summary>
public sealed class DeviceSimulationService : IDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<string, VirtualDevice> _devices;
    private bool _disposed;

    public DeviceSimulationService()
        : this(new VirtualDevice("DEC3000", DeviceKind.DEC3000),
               new VirtualDevice("M4010", DeviceKind.M4010))
    { }

    public DeviceSimulationService(VirtualDevice dec3000, VirtualDevice m4010)
    {
        Dec3000 = dec3000 ?? throw new ArgumentNullException(nameof(dec3000));
        M4010 = m4010 ?? throw new ArgumentNullException(nameof(m4010));
        Devices = Array.AsReadOnly(new[] { Dec3000, M4010 });
        _devices = new Dictionary<string, VirtualDevice>(StringComparer.OrdinalIgnoreCase);
        foreach(var device in Devices)
        {
            _devices.Add(device.Id, device);
            device.Changed += OnDeviceChanged;
        }
    }

    /// <summary>全部设备（固定为 DEC3000、M4010）。</summary>
    public IReadOnlyList<VirtualDevice> Devices { get; }

    /// <summary>Hitek DEC3000。</summary>
    public VirtualDevice Dec3000 { get; }

    /// <summary>Hitek M4010。</summary>
    public VirtualDevice M4010 { get; }

    /// <summary>任一台设备状态变化时转发；参数变化也会触发。</summary>
    public event EventHandler<DeviceChangedEventArgs>? Changed;

    /// <summary>获取两台设备的最新快照。</summary>
    public IReadOnlyList<DeviceSnapshot> GetSnapshots()
        => Devices.Select(d => d.GetSnapshot()).ToArray();

    /// <summary>按 ID 获取设备；不存在时返回 null。ID 不区分大小写。</summary>
    public VirtualDevice? GetDevice(string id)
    {
        lock(_sync)
            return _devices.TryGetValue(id ?? string.Empty, out var device) ? device : null;
    }

    /// <summary>按 ID 获取设备；不存在时抛出 <see cref="KeyNotFoundException"/>。</summary>
    public VirtualDevice GetRequiredDevice(string id)
        => GetDevice(id) ?? throw new KeyNotFoundException($"未找到模拟设备：{id}");

    /// <summary>按型号获取设备。</summary>
    public VirtualDevice GetDevice(DeviceKind kind)
        => kind == DeviceKind.M4010 ? M4010 : Dec3000;

    /// <summary>按 ID 获取最新快照。</summary>
    public DeviceSnapshot GetSnapshot(string id) => GetRequiredDevice(id).GetSnapshot();

    /// <summary>两台设备是否都在线。</summary>
    public bool AllOnline => Devices.All(d => d.IsOnline);

    /// <summary>是否有设备正在测试。</summary>
    public bool IsAnyRunning => Devices.Any(d => d.IsRunning);

    /// <summary>启动全部在线且允许启动的设备，返回成功启动数量。</summary>
    public int StartAll(DeviceStartMode source = DeviceStartMode.Interface)
    {
        var started = 0;
        foreach(var device in Devices)
        {
            if(device.StartTest(source))
                started++;
        }
        return started;
    }

    /// <summary>停止全部设备。</summary>
    public void StopAll()
    {
        foreach(var device in Devices)
            device.StopTest();
    }

    /// <summary>对两台设备执行模拟自检。</summary>
    public IReadOnlyList<SelfCheckResult> RunSelfCheckAll()
        => Devices.Select(d => d.RunSelfCheck()).ToArray();

    /// <summary>设置全部设备在线状态。</summary>
    public void SetAllOnline(bool online)
    {
        foreach(var device in Devices)
            device.SetOnline(online);
    }

    /// <summary>推进所有正在运行的设备。</summary>
    public void TickAll(double seconds)
    {
        foreach(var device in Devices)
            device.Tick(seconds);
    }

    /// <summary>清空两台设备的累计统计。</summary>
    public void ResetAllStatistics()
    {
        foreach(var device in Devices)
            device.ResetStatistics();
    }

    /// <summary>清空两台设备的报文记录。</summary>
    public void ClearAllTraffic()
    {
        foreach(var device in Devices)
            device.ClearTraffic();
    }

    /// <summary>向指定 ID 的设备发送一帧并返回处理结果。</summary>
    public ProtocolResult ProcessData(string deviceId, byte[] data)
        => GetRequiredDevice(deviceId).HandleFrame(data);

    public void Dispose()
    {
        lock(_sync)
        {
            if(_disposed)
                return;
            _disposed = true;
        }

        foreach(var device in Devices)
        {
            device.Changed -= OnDeviceChanged;
            device.Dispose();
        }
    }

    private void OnDeviceChanged(object? sender, DeviceChangedEventArgs e)
        => Changed?.Invoke(sender, e);
}
