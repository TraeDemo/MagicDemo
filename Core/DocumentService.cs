using System.Text.Json;
using System.Text.Json.Nodes;
using Magic.Demo.Batch;

namespace Magic.Demo.Core;

/// <summary>
/// Document editing and local/USB-style file management on the VFS.
/// </summary>
public sealed class DocumentService
{
    public const string DocRoot = ".magicSetting/Doc/";
    public const string UsbRoot = ".magicSetting/USB/Doc/";
    public const string DocInfoPath = ".magicSetting/Sys/DocInfo.json";
    private readonly VirtualFileSystem vfs;
    private readonly DemoStateService state;
    private readonly TemplateLibraryService templates;
    private readonly List<DocumentFileRecord> docs = [];
    private List<DocumentFileRecord> usbDocs = [];
    private int nextId;
    private bool initialized;

    public DocumentService(VirtualFileSystem vfs, DemoStateService state, TemplateLibraryService templates)
    {
        this.vfs = vfs;
        this.state = state;
        this.templates = templates;
    }

    public IReadOnlyList<DocumentFileRecord> Documents => docs;
    public string CurrentName => state.DocName;
    public bool IsDirty { get; private set; }
    public event EventHandler? Changed;

    public async Task InitializeAsync()
    {
        if (initialized) return;
        initialized = true;
        await templates.InitializeAsync();
        LoadDocInfo();
        RefreshDocuments();
        RefreshUsbDocuments();
        EnsureCurrentDocument();
    }

    private void EnsureCurrentDocument()
    {
        var name = CurrentName;
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!vfs.Contains(DocRoot + name + ".json"))
            Save();
    }

    private void LoadDocInfo()
    {
        if (!vfs.TryReadText(DocInfoPath, out var json)) return;
        try
        {
            var root = JsonNode.Parse(json) as JsonObject;
            nextId = root?["NextID"]?.GetValue<int>() ?? 0;
        }
        catch { /* Rebuild IDs from files. */ }
    }

    public void RefreshDocuments()
    {
        docs.Clear();
        var saved = new Dictionary<string, DocInfoMeta>(StringComparer.OrdinalIgnoreCase);
        if (vfs.TryReadText(DocInfoPath, out var json))
        {
            try
            {
                var root = JsonNode.Parse(json) as JsonObject;
                nextId = root?["NextID"]?.GetValue<int>() ?? 0;
                if (root?["Files"] is JsonArray array)
                    foreach (var node in array.OfType<JsonObject>())
                        saved[node["Name"]?.GetValue<string>() ?? ""] = new DocInfoMeta
                        {
                            ID = node["ID"]?.GetValue<int>() ?? 0,
                            MatchCode = node["MatchCode"]?.GetValue<string>()
                        };
            }
            catch { /* Ignore invalid optional metadata. */ }
        }
        foreach (var path in vfs.EnumerateFiles(DocRoot))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith('.')) continue;
            saved.TryGetValue(name, out var meta);
            var count = 0;
            try
            {
                var root = JsonNode.Parse(vfs.ReadAllText(path)) as JsonObject;
                count = root?["Items"] is JsonArray items ? items.Count : 0;
            }
            catch { /* Keep the file visible even if its content is invalid. */ }
            docs.Add(new DocumentFileRecord { ID = meta?.ID ?? nextId++, Name = name, MatchCode = meta?.MatchCode, ItemCount = count });
        }
        // 列表只反映真实存在的文档；没有文件时由空状态/新建流程处理，不能伪造可打开记录。
        docs.Sort((a, b) => a.ID.CompareTo(b.ID));
        SaveDocInfo();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshUsbDocuments()
    {
        usbDocs = vfs.EnumerateFiles(UsbRoot)
            .Select(path => new DocumentFileRecord { Name = Path.GetFileNameWithoutExtension(path), ID = 0 }).ToList();
    }

    private sealed class DocInfoMeta { public int ID { get; init; } public string? MatchCode { get; init; } }

    private void SaveDocInfo()
    {
        var root = new JsonObject { ["NextID"] = nextId };
        var array = new JsonArray();
        foreach (var doc in docs)
            array.Add(new JsonObject { ["ID"] = doc.ID, ["Name"] = doc.Name, ["MatchCode"] = doc.MatchCode });
        root["Files"] = array;
        vfs.WriteIfChanged(DocInfoPath, root.ToJsonString());
    }

    public void SelectDocument(string name)
    {
        if (!vfs.TryReadText(DocRoot + name + ".json", out var json)) return;
        var loaded = DeserializeItems(json);
        if (loaded.Count == 0)
        {
            // An empty document is valid after NewDocument; only malformed JSON is ignored.
            try { JsonNode.Parse(json); } catch { return; }
        }
        state.ReplaceItems(loaded, name);
        IsDirty = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public List<TestDocumentItem> DeserializeItems(string json)
    {
        // Current web documents use the same TestDocumentItem JSON as localStorage.
        // Original MAUI docs are also handled below by converting their serialized parameters.
        try
        {
            var root = JsonNode.Parse(json) as JsonObject;
            if (root?["Items"] is not JsonArray array) return [];
            if (array.Count > 0 && array[0] is JsonObject first && first["Parameters"] is JsonArray)
                return JsonSerializer.Deserialize<List<TestDocumentItem>>(array.ToJsonString()) ?? [];
            return ImportMauiItems(array);
        }
        catch { return []; }
    }

    private List<TestDocumentItem> ImportMauiItems(JsonArray array)
    {
        var result = new List<TestDocumentItem>();
        var index = 0;
        foreach (var node in array.OfType<JsonObject>())
        {
            var type = node["__type"]?.GetValue<string>().Split(':')[0] ?? "Model";
            var item = new TestDocumentItem
            {
                Id = index + 1, Name = TemplateNames.Item(type), Code = type,
                Enabled = (node["Visibility"]?.GetValue<int>() ?? 2) is var v && (v & 2) == 2
            };
            foreach (var (key, value) in node)
            {
                if (value is not JsonObject p || !p.ContainsKey("Visibility")) continue;
                var parameter = ParameterFromJson(key, p);
                if (parameter is not null) item.Parameters.Add(parameter);
            }
            ApplySummary(item);
            result.Add(item);
            index++;
        }
        return result;
    }

    private static DocumentParameter? ParameterFromJson(string key, JsonObject p)
    {
        var visibility = p["Visibility"]?.GetValue<int>() ?? 0;
        if ((visibility & 2) == 0 || key is "MainPolyline" or "SubPolyline" or "Unit" or "TriChannel") return null;
        var parameter = new DocumentParameter
        {
            Key = key, Name = TemplateNames.Translate(key), Unit = UnitFor(key),
            Readonly = p["Readonly"]?.GetValue<bool>() ?? false,
            Min = p["Min"]?.GetValue<double>(), Max = p["Max"]?.GetValue<double>()
        };
        if (p["ItemList"] is JsonArray list)
        {
            parameter.Options = list.OfType<JsonObject>().Select(x => x["Label"]?.GetValue<string>() ?? "").ToList();
            parameter.SelectedIndex = p["Index"]?.GetValue<int>() ?? 0;
        }
        else if (p["Value"] is JsonValue value)
        {
            if (value.GetValueKind() is JsonValueKind.True or JsonValueKind.False)
            {
                parameter.IsBool = true;
                parameter.BoolValue = value.GetValue<bool>();
            }
            else parameter.Value = value.ToJsonString();
        }
        return parameter;
    }

    private static string UnitFor(string key) => key switch
    {
        var k when k.Contains("Time", StringComparison.Ordinal) || k is "IncTime" or "DecTime" or "ChargeLower" => "s",
        var k when k.Contains("Freq", StringComparison.Ordinal) => "Hz",
        var k when k.Contains("Res", StringComparison.Ordinal) => "MΩ",
        var k when k.Contains("Cap", StringComparison.Ordinal) => "nF",
        var k when k.Contains("Current", StringComparison.Ordinal) => "mA",
        _ => ""
    };

    private static void ApplySummary(TestDocumentItem item)
    {
        string? Value(string key)
        {
            var p = item.Parameters.FirstOrDefault(x => x.Key == key);
            return p is null ? null : p.DisplayValue();
        }
        var voltage = Value("OutputVolt_Set") ?? Value("TestVolt") ?? Value("StartVoltage");
        var upper = Value("CurrentUpper") ?? Value("ResUpper") ?? Value("PowerUpper") ?? Value("Upper");
        var time = Value("TestTime_Set") ?? Value("Time_Set") ?? Value("TestTime");
        item.Setting = string.Join(" / ", new[] { voltage is null ? null : $"{voltage} V", upper is null ? null : $"上限 {upper}" }.Where(x => x is not null));
        if (double.TryParse(time, out var seconds)) item.Time = seconds;
        if (double.TryParse(upper, out var limit)) item.Upper = limit;
        item.Unit = item.Code is "IR" or "GB" or "DGB" ? "MΩ" : item.Code is "PW" ? "W" : "mA";
    }

    public void MarkDirty()
    {
        IsDirty = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Save()
    {
        var root = new JsonObject
        {
            ["Items"] = JsonNode.Parse(JsonSerializer.Serialize(state.Items))
        };
        vfs.WriteIfChanged(DocRoot + CurrentName + ".json", root.ToJsonString());
        IsDirty = false;
        RefreshDocuments();
        state.NotifyChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public string SaveAs(string name)
    {
        name = ValidateName(name);
        if (vfs.Contains(DocRoot + name + ".json")) throw new InvalidOperationException("同名程序已存在，请使用其他名称。");
        state.ReplaceItems(state.Items.Select(CloneItem).ToList(), name);
        Save();
        return name;
    }

    public void NewDocument(string name)
    {
        name = ValidateName(name);
        if (vfs.Contains(DocRoot + name + ".json")) throw new InvalidOperationException("同名程序已存在。");
        state.ReplaceItems([], name);
        Save();
    }

    private static string ValidateName(string name)
    {
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("程序名称不能为空。");
        if (name.Any("\\/*?:\"<>|".Contains)) throw new InvalidOperationException("程序名称不能包含 \\ / * ? : \" < > |");
        return name;
    }

    public static TestDocumentItem CloneItem(TestDocumentItem source) => new()
    {
        Id = source.Id, Name = source.Name, Code = source.Code, Enabled = source.Enabled,
        IsParallel = source.IsParallel, Setting = source.Setting, Unit = source.Unit,
        Upper = source.Upper, Lower = source.Lower, Time = source.Time,
        Parameters = source.Parameters.Select(p => new DocumentParameter
        {
            Key = p.Key, Name = p.Name, Unit = p.Unit, Value = p.Value, Min = p.Min, Max = p.Max,
            Readonly = p.Readonly, IsBool = p.IsBool, BoolValue = p.BoolValue,
            Options = [.. p.Options], SelectedIndex = p.SelectedIndex
        }).ToList()
    };

    public TestDocumentItem? InsertFromTemplate(TestTemplate template, int? index)
    {
        var item = new TestDocumentItem
        {
            Name = template.Name, Code = template.Key, Enabled = template.IsVisible,
            Parameters = template.Parameters.Where(p => p.IsVisible && p.IsSet).Select(p => new DocumentParameter
            {
                Key = p.Key, Name = p.Name, Unit = p.Unit, Value = p.ValueText ?? "", Min = p.Min, Max = p.Max,
                Readonly = p.Readonly, IsBool = p.BoolValue is not null, BoolValue = p.BoolValue ?? false,
                Options = [.. p.Options], SelectedIndex = p.Index ?? 0
            }).ToList()
        };
        ApplySummary(item);
        if (!state.InsertItem(item, index)) return null;
        MarkDirty();
        return item;
    }

    public void DeleteDocument(DocumentFileRecord doc)
    {
        // VFS has no delete yet; tombstone through a dedicated list is unnecessary for this demo,
        // so remove from metadata and leave content recoverable in local storage is misleading.
        // Use the actual VFS delete operation below.
        vfs.Delete(DocRoot + doc.Name + ".json");
        RefreshDocuments();
    }

    public void SetMatchCode(DocumentFileRecord doc, string? code)
    {
        doc.MatchCode = code;
        SaveDocInfo();
    }

    public void ExportSelected(IEnumerable<DocumentFileRecord> selected)
    {
        // Download is handled by the page so JS interop stays UI-specific.
    }

    public string ExportDocument(string name) => vfs.ReadAllText(DocRoot + name + ".json");

    public void ExportAll()
    {
        foreach (var path in vfs.EnumerateFiles(DocRoot))
            vfs.WriteIfChanged(UsbRoot + Path.GetFileName(path), vfs.ReadAllText(path));
        RefreshUsbDocuments();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Export(IEnumerable<DocumentFileRecord> selected)
    {
        foreach (var doc in selected)
            if (vfs.TryReadText(DocRoot + doc.Name + ".json", out var json))
                vfs.WriteIfChanged(UsbRoot + doc.Name + ".json", json);
        RefreshUsbDocuments();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<DocumentFileRecord> UsbDocuments => usbDocs;

    public void Import(IEnumerable<DocumentFileRecord> selected)
    {
        foreach (var doc in selected)
            if (vfs.TryReadText(UsbRoot + doc.Name + ".json", out var json))
                vfs.WriteIfChanged(DocRoot + doc.Name + ".json", json);
        RefreshDocuments();
    }

    public int ImportAll()
    {
        var count = 0;
        foreach (var path in vfs.EnumerateFiles(UsbRoot))
        {
            vfs.WriteIfChanged(DocRoot + Path.GetFileName(path), vfs.ReadAllText(path));
            count++;
        }
        RefreshDocuments();
        Changed?.Invoke(this, EventArgs.Empty);
        return count;
    }
}

public static class DocumentParameterExtensions
{
    public static string DisplayValue(this DocumentParameter p) => p.IsBool ? p.BoolValue.ToString() : p.Options.Count > 0 && p.SelectedIndex >= 0 && p.SelectedIndex < p.Options.Count ? p.Options[p.SelectedIndex] : p.Value;
}
