using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Magic.Demo.Batch;

namespace Magic.Demo.Core;

/// <summary>
/// Loads and edits the original test-item template library, not the DesktopPage layout scripts.
/// </summary>
public sealed class TemplateLibraryService
{
    public const string TemplatePath = ".magicSetting/Sys/Template.json";
    private const string AssetPath = "demo/template-library.json";
    private readonly HttpClient http;
    private readonly VirtualFileSystem vfs;
    private readonly DemoStateService state;
    private List<TestTemplate> items = [];
    private bool loaded;

    public TemplateLibraryService(HttpClient http, VirtualFileSystem vfs, DemoStateService state)
    {
        this.http = http;
        this.vfs = vfs;
        this.state = state;
    }

    public IReadOnlyList<TestTemplate> Items => items;
    public event EventHandler? Changed;

    public static IReadOnlyList<PrototypeDefinition> Prototypes { get; } =
    [
        new("ACW", "交流耐压", "Template.json"), new("DCW", "直流耐压", "Template.json"),
        new("IR", "绝缘电阻", "Template.json"), new("GB", "交流接地", "Template.json"),
        new("DGB", "直流接地", "Template.json"), new("OSC", "开路侦测", "Template.json"),
        new("LC", "泄漏电流", "测试项构造函数"), new("PW", "功率测试", "测试项构造函数"),
        new("ST", "低压启动", "测试项构造函数"), new("Wait", "等待测试", "Template.json"),
        new("Delay", "延时", "测试项构造函数")
    ];

    public async Task InitializeAsync()
    {
        if (loaded) return;
        loaded = true;
        string json;
        if (!vfs.TryReadText(TemplatePath, out json) || string.IsNullOrWhiteSpace(json))
        {
            json = await http.GetStringAsync(AssetPath);
            vfs.LoadText(TemplatePath, json);
        }
        Parse(json);
    }

    private void Parse(string json)
    {
        var array = JsonNode.Parse(json) as JsonArray ?? throw new InvalidDataException("Template.json 必须是数组");
        items = [];
        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is not JsonObject raw) continue;
            var discriminator = raw["__type"]?.GetValue<string>() ?? "";
            var key = discriminator.Split(':')[0];
            var template = new TestTemplate
            {
                ID = i,
                Key = key,
                TypeDiscriminator = discriminator,
                TimeStamp = DateTime.TryParse(raw["TimeStamp"]?.GetValue<string>(), out var ts) ? ts : DateTime.Now,
                Visibility = raw["Visibility"]?.GetValue<int>() ?? 0,
                Raw = raw
            };
            foreach (var (name, node) in raw)
            {
                if (node is not JsonObject p || !p.ContainsKey("Visibility")) continue;
                template.Parameters.Add(ReadParameter(name, p));
            }
            items.Add(template);
        }
        Reindex();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static TemplateParameter ReadParameter(string name, JsonObject raw)
    {
        var p = new TemplateParameter
        {
            Key = name,
            Name = TemplateNames.Translate(name),
            Raw = raw,
            IsSet = raw.ContainsKey("Min") || raw.ContainsKey("Max") || raw.ContainsKey("Readonly") || raw.ContainsKey("ItemList"),
            Unit = ExtractUnit(name, raw),
            Scale = raw["Scale"]?.GetValue<int>(),
            Format = raw["Format"]?.GetValue<int>() ?? 0,
            Readonly = raw["Readonly"]?.GetValue<bool>() ?? false,
            Min = GetDouble(raw, "Min"),
            Max = GetDouble(raw, "Max"),
            Index = raw["Index"]?.GetValue<int>(),
            BoolValue = raw["Value"]?.GetValueKind() == JsonValueKind.True || raw["Value"]?.GetValueKind() == JsonValueKind.False
                ? raw["Value"]?.GetValue<bool>() : null
        };
        if (raw["Value"] is JsonValue value && p.BoolValue is null && value.GetValueKind() is JsonValueKind.Number or JsonValueKind.String)
            p.ValueText = value.ToJsonString();
        if (raw["ItemList"] is JsonArray list)
        {
            foreach (var item in list.OfType<JsonObject>())
                p.Options.Add(item["Label"]?.GetValue<string>() ?? item["Value"]?.ToJsonString() ?? "");
        }
        return p;
    }

    private static double? GetDouble(JsonObject raw, string name)
    {
        if (raw[name] is not JsonValue value) return null;
        return value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<double>(out var result) ? result : null;
    }

    // Units are not serialized in Template.json; these are the units assigned by each item's constructor.
    private static readonly Dictionary<string, string> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        ["OutputVolt_Set"] = "V", ["PosvoltSet"] = "V", ["NegvoltSet"] = "V", ["StartVoltage"] = "V",
        ["VoltUpper"] = "V", ["VoltLower"] = "V", ["OCVolt"] = "V", ["OffsetVolt"] = "V",
        ["TestTime_Set"] = "s", ["TestTime"] = "s", ["IncTime"] = "s", ["DecTime"] = "s",
        ["ExtendTime"] = "s", ["ChargeLower"] = "s", ["Time_Set"] = "s", ["Time"] = "s",
        ["OutputFreq"] = "Hz", ["OutputFreq_Set"] = "Hz",
        ["StdCap"] = "nF", ["OffsetCap"] = "nF", ["CapUpper"] = "%", ["CapLower"] = "%",
        ["PowerUpper"] = "W", ["PowerLower"] = "W", ["TestPower"] = "W",
        ["FactorUpper"] = "", ["FactorLower"] = "", ["PowerFactor"] = "",
        ["ResUpper"] = "MΩ", ["ResLower"] = "MΩ", ["TestRes"] = "MΩ", ["OffsetRes"] = "MΩ",
        ["OutputCurrent_Set"] = "A", ["OutputCurrent"] = "A", ["Upper"] = "mΩ", ["Lower"] = "mΩ",
        ["OffsetValue"] = "mΩ", ["OffsetUpper"] = "mΩ", ["TestVolt"] = "V",
        ["CurrentUpper"] = "mA", ["CurrentLower"] = "mA", ["OffsetCurrent"] = "mA", ["TestCurrent"] = "mA"
    };

    private static string ExtractUnit(string key, JsonObject raw)
    {
        if (raw["Unit"] is JsonValue unit && unit.GetValueKind() == JsonValueKind.String) return unit.GetValue<string>();
        return Units.GetValueOrDefault(key, "");
    }

    public void Reindex()
    {
        for (var i = 0; i < items.Count; i++) items[i].ID = i;
    }

    public TestTemplate AddPrototype(string key, int? afterId)
    {
        var source = items.FirstOrDefault(x => x.Key == key);
        TestTemplate template;
        if (source is not null)
        {
            template = Clone(source);
            template.TimeStamp = DateTime.Now;
            template.Raw["TimeStamp"] = template.TimeStamp.ToString("O");
        }
        else
        {
            template = CreateFromConstructor(key);
        }
        var index = afterId is { } id && id >= 0 && id < items.Count ? id + 1 : items.Count;
        items.Insert(index, template);
        Reindex();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
        return template;
    }

    private static TestTemplate Clone(TestTemplate source)
    {
        var raw = source.Raw.DeepClone().AsObject();
        return ReadTemplate(raw);
    }

    private static TestTemplate ReadTemplate(JsonObject raw)
    {
        var key = raw["__type"]?.GetValue<string>().Split(':')[0] ?? "Unknown";
        var template = new TestTemplate
        {
            Key = key,
            TypeDiscriminator = raw["__type"]?.GetValue<string>() ?? $"{key}:#Magic.Models.TestItems",
            Raw = raw,
            Visibility = raw["Visibility"]?.GetValue<int>() ?? 0,
            TimeStamp = DateTime.Now
        };
        foreach (var (name, node) in raw)
            if (node is JsonObject p && p.ContainsKey("Visibility")) template.Parameters.Add(ReadParameter(name, p));
        return template;
    }

    private static TestTemplate CreateFromConstructor(string key)
    {
        // Base values mirror the actual constructors for types absent from the shipped Template.json.
        // They are editable prototype defaults, not fabricated entries from that JSON file.
        var raw = new JsonObject
        {
            ["__type"] = $"{key}:#Magic.Models.TestItems",
            ["TimeStamp"] = DateTime.Now.ToString("O"),
            ["Visibility"] = key == "Delay" ? 3 : 23
        };
        var definitions = new (string Name, double Value, double Min, double Max, string Unit)[] { };
        definitions = key switch
        {
            "Delay" => [("Time_Set", 0, 0, 9999, "s")],
            "LC" => new (string Name, double Value, double Min, double Max, string Unit)[] { ("OutputVolt_Set", 233, 60, 300, "V"), ("CurrentUpper", .05, 0, 100, "mA"), ("CurrentLower", 0, 0, 100, "mA"), ("TestTime_Set", 2, 0, 999.9, "s"), ("OutputFreq_Set", 50, 45, 65, "Hz") },
            "PW" => new (string Name, double Value, double Min, double Max, string Unit)[] { ("OutputVolt_Set", 220, 0, 300, "V"), ("PowerUpper", 500, 0, 36000, "W"), ("PowerLower", 0, 0, 36000, "W"), ("CurrentUpper", 40, 0, 1000, "A"), ("CurrentLower", 0, 0, 1000, "A"), ("TestTime_Set", 10, 0, 999.9, "s"), ("OutputFreq_Set", 50, 45, 65, "Hz") },
            "ST" => new (string Name, double Value, double Min, double Max, string Unit)[] { ("OutputVolt_Set", 220, 0, 300, "V"), ("CurrentUpper", 20, 0, 40, "A"), ("CurrentLower", 0, 0, 40, "A"), ("TestTime_Set", 10, 0, 999.9, "s"), ("OutputFreq_Set", 50, 45, 65, "Hz") },
            _ => []
        };
        foreach (var (name, value, min, max, _) in definitions)
        {
            raw[name] = new JsonObject
            {
                ["Scale"] = name.Contains("Current") && key != "LC" ? 2 : 1,
                ["Format"] = 0, ["Min"] = min, ["Max"] = max, ["Value"] = value,
                ["Readonly"] = false, ["Visibility"] = name.Contains("Time") || name.Contains("Freq") ? 34 : 51
            };
        }
        return ReadTemplate(raw);
    }

    public TestTemplate Duplicate(TestTemplate source)
    {
        var clone = Clone(source);
        clone.TimeStamp = DateTime.Now;
        clone.Raw["TimeStamp"] = clone.TimeStamp.ToString("O");
        var index = items.IndexOf(source);
        items.Insert(index + 1, clone);
        Reindex();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
        return clone;
    }

    public void Move(TestTemplate item, bool up)
    {
        var index = items.IndexOf(item);
        var target = up ? index - 1 : index + 1;
        if (index < 0 || target < 0 || target >= items.Count) return;
        items.RemoveAt(index);
        items.Insert(target, item);
        Reindex();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Remove(IEnumerable<TestTemplate> templates)
    {
        foreach (var item in templates.ToList()) items.Remove(item);
        Reindex();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateParameter(TestTemplate template, TemplateParameter parameter)
    {
        if (parameter.ValueText is not null && double.TryParse(parameter.ValueText, out var number))
            parameter.Raw["Value"] = number;
        if (parameter.BoolValue is { } b) parameter.Raw["Value"] = b;
        if (parameter.Index is { } index) parameter.Raw["Index"] = index;
        if (parameter.Min is { } min) parameter.Raw["Min"] = min;
        if (parameter.Max is { } max) parameter.Raw["Max"] = max;
        parameter.Raw["Scale"] = parameter.Scale;
        parameter.Raw["Format"] = parameter.Format;
        parameter.Raw["Readonly"] = parameter.Readonly;
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Save()
    {
        var array = new JsonArray();
        foreach (var item in items) array.Add(item.Raw.DeepClone());
        vfs.WriteIfChanged(TemplatePath, array.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
        _ = state.PersistPublicAsync();
    }

    public string Export(IEnumerable<TestTemplate> selected)
    {
        var array = new JsonArray();
        foreach (var item in selected) array.Add(item.Raw.DeepClone());
        return array.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    public async Task<int> ImportAsync(string json)
    {
        var array = JsonNode.Parse(json) as JsonArray ?? throw new InvalidDataException("请选择模板 JSON 数组");
        var count = 0;
        foreach (var node in array.OfType<JsonObject>())
        {
            var imported = ReadTemplate(node);
            var existing = items.FirstOrDefault(x => x.TimeStamp == imported.TimeStamp);
            if (existing is not null)
            {
                var index = items.IndexOf(existing);
                items[index] = imported;
            }
            else items.Add(imported);
            count++;
        }
        Reindex();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
        return count;
    }
}
