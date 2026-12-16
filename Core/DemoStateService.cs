using System.Net.Http.Json;
using System.Text.Json;
using Magic.Demo.Batch;
using Magic.Demo.Devices;

namespace Magic.Demo.Core;

public sealed class DemoStateService
{
    private const string StorageKey = "magic-demo-state-v1";
    private const int MaxItemCount = 50;
    private const string DefaultDocName = "电机安规综合测试程序";
    private const string DefaultProductCode = "M20261209001";
    private readonly HttpClient http;
    private readonly VirtualFileSystem vfs;
    private readonly DeviceSimulationService devices;
    private readonly DemoConfigService? config;
    private readonly List<TestRecord> records = [];
    private readonly Dictionary<Guid, RunContext> runContexts = [];
    private List<TestDocumentItem> items = [];
    private bool initialized;
    private bool restoring;
    private bool vfsSubscribed;

    public DemoStateService(HttpClient http, VirtualFileSystem vfs, DeviceSimulationService devices)
        : this(http, vfs, devices, null)
    {
    }

    public DemoStateService(HttpClient http, VirtualFileSystem vfs, DeviceSimulationService devices, DemoConfigService config)
    {
        this.http = http;
        this.vfs = vfs;
        this.devices = devices;
        this.config = config;
        devices.Changed += (_, e) =>
        {
            if (e.DeviceId.Equals("DEC3000", StringComparison.OrdinalIgnoreCase))
                HandleDeviceChanged(e.Snapshot);
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? Changed;
    public List<TestDocumentItem> Items => items;
    public IReadOnlyList<TestRecord> Records => records;
    public List<DemoOrder> Orders { get; private set; } = [];
    public string ProductCode { get; set; } = DefaultProductCode;
    public string DocName { get; set; } = DefaultDocName;
    public string? SelectedOrderId { get; set; }
    public string CurrentUser => "Admin";
    public bool IsBusy { get; private set; }
    public string? Notice { get; set; }
    public string? LastError { get; private set; }

    public DemoOrder? SelectedOrder => Orders.FirstOrDefault(x => x.Id == SelectedOrderId);

    public void SetError(string? message)
    {
        LastError = string.IsNullOrWhiteSpace(message) ? null : message;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task InitializeAsync()
    {
        if (initialized) return;
        initialized = true;
        EnsureVfsSubscribed();
        try
        {
            await LoadInitialVfsAsync();
        }
        catch (Exception ex)
        {
            LastError = $"初始配置加载失败，已使用内置演示配置：{ex.Message}";
        }
        try
        {
            await LoadOrdersAsync();
        }
        catch (Exception ex)
        {
            LastError = string.IsNullOrWhiteSpace(LastError)
                ? $"订单数据加载失败，当前以本地演示模式运行：{ex.Message}"
                : LastError + $" 订单数据加载失败：{ex.Message}";
            Orders = [];
        }
        items = CreateDefaultItems();
        await RestoreLocalStateAsync();
        ValidateSelectedOrder();
        SyncDeviceParameters();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static List<TestDocumentItem> CreateDefaultItems() =>
    [
        new() { Id = 1, Name = "交流耐压", Code = "ACW", Setting = "5.00 kV / 5.00 mA", Unit = "kV / mA", Upper = 5, Time = 5 },
        new() { Id = 2, Name = "绝缘电阻", Code = "IR", Setting = "500 V / ≥100 MΩ", Unit = "MΩ", Upper = 500, Lower = 100, Time = 3 },
        new() { Id = 3, Name = "接地电阻", Code = "GB", Setting = "25 A / ≤100 mΩ", Unit = "mΩ", Upper = 100, Time = 4 },
        new() { Id = 4, Name = "泄漏电流", Code = "LC", Setting = "220 V / ≤3.50 mA", Unit = "mA", Upper = 3.5, Time = 5, IsParallel = true },
        new() { Id = 5, Name = "直流耐压", Code = "DCW", Setting = "1.50 kV / 2.00 mA", Unit = "kV / mA", Upper = 1.5, Time = 4 }
    ];

    private void ValidateSelectedOrder()
    {
        if (SelectedOrderId is not null && SelectedOrder is null)
            SelectedOrderId = null;
    }

    private async Task LoadInitialVfsAsync()
    {
        var manifest = await http.GetFromJsonAsync<string[]>("demo/root-manifest.json") ?? [];
        foreach (var file in manifest)
        {
            // Static publishing omits dot-directories, so ship this one as magicSetting
            // and map it back to the original .magicSetting VFS path used by the BAT files.
            var normalized = VirtualFileSystem.NormalizePath(file.Replace("magicSetting/", ".magicSetting/", StringComparison.OrdinalIgnoreCase));
            var response = await http.GetAsync("demo/root/" + Uri.EscapeDataString(file).Replace("%2F", "/"));
            response.EnsureSuccessStatusCode();
            var text = await response.Content.ReadAsStringAsync();
            vfs.LoadText(normalized, text, overwrite: false);
        }
        vfs.LoadText("Magic/Views/DesktopPage.xaml", await http.GetStringAsync("demo/Script/DesktopPage.网格视图.xaml"), overwrite: false);
    }

    private void EnsureVfsSubscribed()
    {
        if (vfsSubscribed) return;
        vfsSubscribed = true;
        vfs.Changed += (_, _) =>
        {
            if (!restoring) _ = PersistAsync();
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    private async Task LoadOrdersAsync()
    {
        var seed = await http.GetFromJsonAsync<OrderSeed>("demo/orders.json");
        Orders = seed?.Orders ?? [];
    }

    public void SelectOrder(string? id)
    {
        SelectedOrderId = Orders.Any(x => x.Id == id) ? id : null;
        Notice = SelectedOrder is null ? null : $"已载入 {SelectedOrder.Customer} / {SelectedOrder.ReviewNo} 的配置上下文";
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
    }

    public void ReplaceItems(List<TestDocumentItem> newItems, string? docName = null)
    {
        items = newItems ?? [];
        if (!string.IsNullOrWhiteSpace(docName)) DocName = docName;
        for (var i = 0; i < items.Count; i++) items[i].Id = i + 1;
        SyncDeviceParameters();
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
    }

    public bool InsertItem(TestDocumentItem item, int? index = null)
    {
        if (item is null || items.Count >= MaxItemCount) return false;
        var at = index is { } requestedIndex ? Math.Clamp(requestedIndex, 0, items.Count) : items.Count;
        items.Insert(at, item);
        for (var i = 0; i < items.Count; i++) items[i].Id = i + 1;
        SyncDeviceParameters();
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
        return true;
    }

    public void RemoveItem(TestDocumentItem item)
    {
        items.Remove(item);
        for (var i = 0; i < items.Count; i++) items[i].Id = i + 1;
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
    }

    public void MoveItem(TestDocumentItem item, bool up)
    {
        var index = items.IndexOf(item);
        var target = up ? index - 1 : index + 1;
        if (index < 0 || target < 0 || target >= items.Count) return;
        items.RemoveAt(index);
        items.Insert(target, item);
        for (var i = 0; i < items.Count; i++) items[i].Id = i + 1;
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
    }

    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public void SetProductCode(string code)
    {
        ProductCode = code ?? "";
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
    }

    public void ToggleItem(int id)
    {
        var item = items.FirstOrDefault(x => x.Id == id);
        if (item is null) return;
        item.Enabled = !item.Enabled;
        SyncDeviceParameters();
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
    }

    public void UpdateItem(TestDocumentItem item)
    {
        var existing = items.FirstOrDefault(x => x.Id == item.Id);
        if (existing is null) return;
        var index = items.IndexOf(existing);
        items[index] = item;
        SyncDeviceParameters();
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
    }

    public void ApplyItemToDevice(TestDocumentItem item)
    {
        var p = devices.Dec3000.Parameters;
        var step = CreateDeviceStep(item);
        p.OutputVoltageVolts = step.VoltageVolts;
        p.CurrentUpperMilliamps = step.CurrentUpperMilliamps;
        p.CurrentLowerMilliamps = step.CurrentLowerMilliamps;
        p.TestTimeSeconds = step.HoldSeconds;
        p.TestKind = step.Kind;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>把文档参数转换为单步模拟设定；缺失参数时保留合理的演示默认值。</summary>
    public static DeviceStepConfiguration CreateDeviceStep(TestDocumentItem item)
    {
        var kind = Enum.TryParse<DeviceTestKind>(item.Code, ignoreCase: true, out var parsed) ? parsed : DeviceTestKind.ACW;
        var voltageText = Parameter(item, "OutputVolt_Set", "TestVolt", "StartVoltage", "Voltage_Set");
        var upperText = Parameter(item, "CurrentUpper", "ResUpper", "PowerUpper", "Upper", "CurrentUpper_Set");
        var lowerText = Parameter(item, "CurrentLower", "ResLower", "PowerLower", "Lower", "CurrentLower_Set");
        var voltage = ParseNumber(voltageText);
        var upper = ParseNumber(upperText);
        var lower = ParseNumber(lowerText);
        // 旧版摘要使用 kV/A 等显示单位，原始参数通常为 V/mA/MΩ；仅在没有原始参数时从摘要推断。
        if (voltage is null && kind is not (DeviceTestKind.GB or DeviceTestKind.DGB))
        {
            voltage = ParseNumber(item.Setting);
            if (voltage is > 0 and < 100) voltage *= 1000;
        }
        voltage ??= kind switch { DeviceTestKind.IR => 500, DeviceTestKind.GB or DeviceTestKind.DGB => 6, DeviceTestKind.LC => 220, _ => 1000 };
        upper ??= item.Upper > 0 ? item.Upper : kind switch
        {
            DeviceTestKind.IR => 100,
            DeviceTestKind.GB => 100,
            DeviceTestKind.LC => 3.5,
            _ => 5
        };
        lower ??= item.Lower;

        return kind switch
        {
            DeviceTestKind.IR => new DeviceStepConfiguration
            {
                Kind = kind, VoltageVolts = voltage.Value,
                ResistanceUpperMegaohms = Math.Max(Math.Max(upper.Value, lower.Value), Math.Max(lower.Value, item.Lower) * 1.5),
                ResistanceLowerMegaohms = lower.Value > 0 ? lower.Value : item.Lower,
                CurrentUpperMilliamps = 20, HoldSeconds = Math.Clamp(item.Time, .1, 999.9)
            },
            DeviceTestKind.GB or DeviceTestKind.DGB => new DeviceStepConfiguration
            {
                Kind = kind, VoltageVolts = voltage.Value,
                ResistanceUpperMegaohms = Math.Max(upper.Value, lower.Value) / 1000.0,
                ResistanceLowerMegaohms = 0, CurrentUpperMilliamps = 200,
                CurrentLowerMilliamps = 0, HoldSeconds = Math.Clamp(item.Time, .1, 999.9)
            },
            DeviceTestKind.LC => new DeviceStepConfiguration
            {
                Kind = kind, VoltageVolts = voltage.Value,
                CurrentUpperMilliamps = upper.Value, CurrentLowerMilliamps = lower.Value,
                HoldSeconds = Math.Clamp(item.Time, .1, 999.9)
            },
            _ => new DeviceStepConfiguration
            {
                Kind = kind, VoltageVolts = voltage.Value,
                CurrentUpperMilliamps = upper.Value, CurrentLowerMilliamps = lower.Value,
                HoldSeconds = Math.Clamp(item.Time, .1, 999.9)
            }
        };
    }

    private static string? Parameter(TestDocumentItem item, params string[] keys)
    {
        foreach (var key in keys)
        {
            var value = item.Parameters.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.DisplayValue();
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }

    private static double? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(text.Replace(",", ""), @"[-+]?\d+(?:\.\d+)?");
        return match.Success && double.TryParse(match.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    public void SyncDeviceParameters()
    {
        var enabled = items.Where(x => x.Enabled).ToList();
        var p = devices.Dec3000.Parameters;
        if (enabled.Count == 0)
        {
            p.StepCount = 1;
            return;
        }
        p.StepCount = Math.Clamp(enabled.Count, 1, 20);
        p.TestTimeSeconds = Math.Clamp(enabled.Average(x => Math.Max(0.1, x.Time)), 0.1, 999.9);
    }

    /// <summary>固定一次运行与启用项的映射，避免运行中编辑或切换文档造成串项。</summary>
    public void BeginRun()
    {
        var runId = devices.Dec3000.GetSnapshot().Run?.RunId;
        if (runId is null) return;
        runContexts[runId.Value] = new RunContext(
            items.Where(x => x.Enabled).Select(x => new RunItem(x.Id, x.Name, x.Code)).ToList(),
            SelectedOrder?.ReviewNo ?? "DEMO-LOCAL",
            ProductCode);
    }

    public void BeginRun(Guid runId)
    {
        runContexts[runId] = new RunContext(
            items.Where(x => x.Enabled).Select(x => new RunItem(x.Id, x.Name, x.Code)).ToList(),
            SelectedOrder?.ReviewNo ?? "DEMO-LOCAL",
            ProductCode);
    }

    private void HandleDeviceChanged(DeviceSnapshot snapshot)
    {
        var run = snapshot.Run;
        if (run is null) return;
        if (run.State == DeviceRunState.Running)
        {
            if (!runContexts.ContainsKey(run.RunId)) BeginRun(run.RunId);
            return;
        }
        CaptureFinishedRun(snapshot);
    }

    private void CaptureFinishedRun(DeviceSnapshot snapshot)
    {
        var run = snapshot.Run;
        if (run is null || (run.State != DeviceRunState.Completed && run.State != DeviceRunState.Stopped)) return;
        if (!runContexts.TryGetValue(run.RunId, out var context))
        {
            // 兼容页面直接调用 DeviceSimulationService.StartAll 的入口；只按完成步骤记录。
            context = new RunContext(
                items.Where(x => x.Enabled).Select(x => new RunItem(x.Id, x.Name, x.Code)).ToList(),
                SelectedOrder?.ReviewNo ?? "DEMO-LOCAL",
                ProductCode);
            runContexts[run.RunId] = context;
        }
        if (context.Captured) return;
        // 停止事件可能先于最终快照到达；只有所有步骤都已有明确终态时才一次性落记录。
        if (run.Steps.Any(x => !x.IsCompleted)) return;
        context.Captured = true;
        RefreshSavePolicy();
        var saveOk = config?.Current.IsSaveOK ?? true;
        var saveNg = config?.Current.IsSaveNG ?? true;
        for (var i = 0; i < run.Steps.Count; i++)
        {
            var step = run.Steps[i];
            if (step.Status == DeviceStepStatus.Stop || step.CompletedAt is null) continue;
            var passed = step.Status == DeviceStepStatus.OK;
            if (passed ? !saveOk : !saveNg) continue;
            // step.Index 是设备协议步号；运行快照的列表下标才与本次启用项顺序一致。
            var item = context.Items.ElementAtOrDefault(i) ?? context.Items.ElementAtOrDefault(step.Index);
            records.Insert(0, new TestRecord
            {
                Id = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant(),
                Time = step.CompletedAt ?? DateTimeOffset.Now,
                OrderNo = context.OrderNo,
                ProductCode = context.ProductCode,
                Item = item?.Name ?? step.Name,
                Result = passed ? "OK" : "NG",
                MainValue = step.MainReading,
                SubValue = step.SubReading,
                Duration = step.DurationSeconds
            });
        }
        if (records.Count > 200) records.RemoveRange(200, records.Count - 200);
        foreach (var oldId in runContexts.Keys.Where(id => id != run.RunId).ToList())
            if (runContexts.TryGetValue(oldId, out var old) && old.Captured) runContexts.Remove(oldId);
        _ = PersistAsync();
    }

    private void RefreshSavePolicy()
    {
        if (config is null) return;
        try
        {
            // SettingRoot 在部分重置/解析路径中可能仍是旧快照；记录前按当前 VFS 再刷新一次。
            config.Refresh();
            var current = config.Current;
            var root = config.SettingRoot;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object) return;
            if (root.TryGetProperty("IsSaveOK", out var ok) && (ok.ValueKind == System.Text.Json.JsonValueKind.True || ok.ValueKind == System.Text.Json.JsonValueKind.False))
                current.IsSaveOK = ok.GetBoolean();
            if (root.TryGetProperty("IsSaveNG", out var ng) && (ng.ValueKind == System.Text.Json.JsonValueKind.True || ng.ValueKind == System.Text.Json.JsonValueKind.False))
                current.IsSaveNG = ng.GetBoolean();
        }
        catch { /* 配置不可读时保留安全默认值：OK/NG 均记录。 */ }
    }

    /// <summary>只清空测试报告，不重置设备累计统计。</summary>
    public void ClearRecords()
    {
        records.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
        _ = PersistAsync();
    }

    /// <summary>兼容报告页现有按钮：仅清空报告记录。</summary>
    public void ResetStatistics() => ClearRecords();

    /// <summary>同时清空设备累计统计和报告记录，供桌面“统计清零”使用。</summary>
    public void ResetAllStatistics()
    {
        devices.ResetAllStatistics();
        ClearRecords();
    }

    public void ResetDeviceStatistics() => devices.ResetAllStatistics();

    private sealed class RunContext(List<RunItem> items, string orderNo, string productCode)
    {
        public List<RunItem> Items { get; } = items;
        public string OrderNo { get; } = orderNo;
        public string ProductCode { get; } = productCode;
        public bool Captured { get; set; }
    }

    private sealed record RunItem(int Id, string Name, string Code);

    public async Task ResetDemoAsync()
    {
        EnsureVfsSubscribed();
        restoring = true;
        Orders = [];
        SelectedOrderId = null;
        Notice = null;
        LastError = null;
        try
        {
            devices.StopAll();
            devices.ResetAllStatistics();
            records.Clear();
            runContexts.Clear();
            items = CreateDefaultItems();
            DocName = DefaultDocName;
            ProductCode = DefaultProductCode;
            SyncDeviceParameters();

            // 静默清空后重新载入初始树，最后通过一次 Restore 通知配置和用户服务，避免重入刷新。
            vfs.Restore(new PersistedDemoState(), raiseEvent: false);
            await LoadInitialVfsAsync();
            var manifest = await http.GetFromJsonAsync<string[]>("demo/root-manifest.json") ?? [];
            foreach (var file in manifest)
            {
                var normalized = VirtualFileSystem.NormalizePath(file.Replace("magicSetting/", ".magicSetting/", StringComparison.OrdinalIgnoreCase));
                var text = await http.GetStringAsync("demo/root/" + Uri.EscapeDataString(file).Replace("%2F", "/"));
                vfs.LoadText(normalized, text);
            }
            vfs.LoadText("Magic/Views/DesktopPage.xaml", await http.GetStringAsync("demo/Script/DesktopPage.网格视图.xaml"));
            vfs.WriteData("Magic/Resources/Images/logo.png", "");
            await LoadOrdersAsync();
            await ClearLocalAsync();
        }
        catch (Exception ex)
        {
            LastError = $"恢复默认演示数据时部分内容加载失败：{ex.Message}";
        }
        finally
        {
            // LoadText 不逐文件发事件；以一次最终 Reset 通知配置、用户等服务重新加载当前树。
            // 即使部分静态资源加载失败，也要让已经恢复的 Setting.json 等内容生效。
            vfs.Restore(new PersistedDemoState
            {
                TextFiles = vfs.Snapshot().ToDictionary(x => x.Key, x => x.Value),
                DataFiles = vfs.DataSnapshot().ToDictionary(x => x.Key, x => x.Value)
            });
            restoring = false;
        }
        Changed?.Invoke(this, EventArgs.Empty);
        if (LastError is null) await PersistAsync();
    }

    private async Task RestoreLocalStateAsync()
    {
        try
        {
            var json = await JSInterop.GetLocalStorageAsync(StorageKey);
            if (string.IsNullOrWhiteSpace(json)) return;
            var state = JsonSerializer.Deserialize<PersistedDemoState>(json);
            if (state is null) return;
            state.TextFiles ??= [];
            state.DataFiles ??= [];
            state.Records ??= [];
            restoring = true;
            vfs.Restore(state);
            // null 表示旧版本没有保存 Items；空列表是用户有意新建的空程序，必须原样恢复。
            if (state.Items is not null)
            {
                items = state.Items.Where(x => x is not null).Take(MaxItemCount).ToList();
                for (var i = 0; i < items.Count; i++) items[i].Id = i + 1;
            }
            records.AddRange(state.Records.Where(x => x is not null).Take(200));
            SelectedOrderId = state.SelectedOrderId;
            if (state.DocName is not null) DocName = state.DocName;
            if (state.ProductCode is not null) ProductCode = state.ProductCode;
            ValidateSelectedOrder();
        }
        catch
        {
            // A malformed or unavailable localStorage entry must not prevent the demo from starting.
        }
        finally { restoring = false; }
    }

    public Task PersistPublicAsync() => PersistAsync();

    private async Task PersistAsync()
    {
        if (!initialized || restoring) return;
        try
        {
            var state = new PersistedDemoState
            {
                TextFiles = vfs.Snapshot().ToDictionary(x => x.Key, x => x.Value),
                DataFiles = vfs.DataSnapshot().Where(x => !string.IsNullOrEmpty(x.Value)).ToDictionary(x => x.Key, x => x.Value),
                Items = items,
                Records = records.Take(100).ToList(),
                SelectedOrderId = SelectedOrderId,
                DocName = DocName,
                ProductCode = ProductCode
            };
            await JSInterop.SetLocalStorageAsync(StorageKey, JsonSerializer.Serialize(state));
        }
        catch { /* Persistence is best effort; the in-memory VFS remains authoritative. */ }
    }

    private async Task ClearLocalAsync() => await JSInterop.RemoveLocalStorageAsync(StorageKey);
}
