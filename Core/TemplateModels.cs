using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Magic.Demo.Core;

/// <summary>One test-item template row from the original .magicSetting/Sys/Template.json.</summary>
public sealed class TestTemplate
{
    public int ID { get; set; }
    public string Key { get; set; } = "";
    public string TypeDiscriminator { get; set; } = "";
    public string Name => TemplateNames.Item(Key);
    public DateTime TimeStamp { get; set; }
    public int Visibility { get; set; }
    public int Note { get; set; }
    public JsonObject Raw { get; set; } = new();
    public List<TemplateParameter> Parameters { get; set; } = [];

    public bool IsVisible { get => HasFlag(2); set => SetFlag(2, value); }
    public bool IsHighlight { get => HasFlag(1); set => SetFlag(1, value); }
    public bool IsOffset { get => HasFlag(4); set => SetFlag(4, value); }
    public bool IsReport { get => HasFlag(16); set => SetFlag(16, value); }

    public bool HasFlag(int bit) => (Visibility & bit) == bit;
    private void SetFlag(int bit, bool value)
    {
        Visibility = value ? Visibility | bit : Visibility & ~bit;
        Raw["Visibility"] = Visibility;
    }

    public DateTime? ParsedTimeStamp => DateTime.TryParse(TimeStamp.ToString(), out var dt) ? dt : null;
}

public sealed class TemplateParameter
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public JsonObject Raw { get; set; } = new();
    public bool IsSet { get; set; }
    public bool IsResult => !IsSet;
    public string Unit { get; set; } = "";
    public int? Scale { get; set; }
    public int Format { get; set; }
    public bool Readonly { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public string? ValueText { get; set; }
    public bool? BoolValue { get; set; }
    public int? Index { get; set; }
    public List<string> Options { get; set; } = [];

    public int Visibility
    {
        get => Raw["Visibility"]?.GetValue<int>() ?? 0;
        set { Raw["Visibility"] = value; }
    }

    public bool IsVisible { get => Has(2); set => Set(2, value); }
    public bool IsHighlight { get => Has(1); set => Set(1, value); }
    public bool IsOffset { get => Has(4); set => Set(4, value); }
    public bool IsReport { get => Has(16); set => Set(16, value); }
    public bool IsRegister { get => Has(32); set => Set(32, value); }

    private bool Has(int bit) => (Visibility & bit) == bit;
    private void Set(int bit, bool value) => Visibility = value ? Visibility | bit : Visibility & ~bit;

    public string Display => ValueText ?? (BoolValue?.ToString() ?? Index?.ToString() ?? "—");
}

public sealed record PrototypeDefinition(string Key, string Name, string Source);

public static class TemplateNames
{
    private static readonly Dictionary<string, string> Items = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ACW"] = "交流耐压", ["DCW"] = "直流耐压", ["IR"] = "绝缘电阻", ["GB"] = "交流接地",
        ["DGB"] = "直流接地", ["OSC"] = "开路侦测", ["Wait"] = "等待测试", ["Delay"] = "延时",
        ["LC"] = "泄漏电流", ["PW"] = "功率测试", ["ST"] = "低压启动",
        ["OutputVolt"] = "输出电压", ["TestCurrent"] = "测试电流", ["OutputVolt_Set"] = "输出电压设定",
        ["CurrentUpper"] = "电流上限", ["CurrentLower"] = "电流下限", ["TestTime_Set"] = "测试时间",
        ["IncTime"] = "缓升时间", ["DecTime"] = "缓降时间", ["OffsetCurrent"] = "电流补偿",
        ["TriChannel"] = "测试通道", ["Unit"] = "单位", ["MainPolyline"] = "主曲线",
        ["SubPolyline"] = "副曲线", ["StartVoltage"] = "起始电压", ["PolylineStep"] = "曲线步长",
        ["OffsetSwitch"] = "补偿开关", ["OutputFreq"] = "输出频率", ["OutputFreq_Set"] = "输出频率",
        ["ArcLevel_Set"] = "电弧等级", ["ParallelSwitch"] = "并行开关", ["CurrentScope"] = "电流档位",
        ["TestTime"] = "测试时间", ["TestStatus"] = "测试状态", ["PosvoltSet"] = "正电压设定",
        ["NegvoltSet"] = "负电压设定", ["IncUpper"] = "缓升上限", ["ChargeLower"] = "充电下限",
        ["ExtendTime"] = "延长时间", ["InverseSwitch"] = "反向开关", ["TestRes"] = "测试电阻",
        ["ResUpper"] = "电阻上限", ["ResLower"] = "电阻下限", ["OffsetRes"] = "电阻补偿",
        ["OutputCurrent"] = "输出电流", ["TestVolt"] = "测试电压", ["OutputCurrent_Set"] = "输出电流设定",
        ["Upper"] = "上限", ["Lower"] = "下限", ["VoltUpper"] = "电压上限", ["VoltLower"] = "电压下限",
        ["OCVolt"] = "开路电压", ["TestMode_Set"] = "测试模式", ["OffsetValue"] = "补偿值",
        ["OffsetVolt"] = "电压补偿", ["TestCap"] = "测试电容", ["StdCap"] = "标准电容",
        ["CapUpper"] = "电容上限", ["CapLower"] = "电容下限", ["OffsetCap"] = "电容补偿",
        ["Reserve_0"] = "保留参数 0", ["Reserve_1"] = "保留参数 1", ["Stage"] = "阶段",
        ["PowerUpper"] = "功率上限", ["PowerLower"] = "功率下限", ["FactorUpper"] = "功因上限",
        ["FactorLower"] = "功因下限", ["TestPower"] = "测试功率", ["PowerFactor"] = "功率因数",
        ["VoltageAlarm"] = "电压报警", ["CurrentAlarm"] = "电流报警", ["FactorAlarm"] = "功因报警",
        ["LiveSwitch"] = "带电开关", ["JudgeMode"] = "判定方式", ["PowersupplyState"] = "电源状态",
        ["PowersupplyPolar"] = "电源极性", ["Tct0"] = "测试网络 0", ["Tct1"] = "测试网络 1",
        ["Tct2"] = "测试网络 2", ["Tct3"] = "测试网络 3", ["Tct5"] = "测试网络 5",
        ["NetState"] = "N 线状态", ["Time"] = "时间", ["Time_Set"] = "延时时间"
    };

    public static string Item(string key) => Items.GetValueOrDefault(key, SplitWords(key));

    // Mirrors App.Translate: split at the underscore, look up the whole key, then split CamelCase.
    public static string Translate(string key)
    {
        key = key.Split('_')[0];
        if (Items.TryGetValue(key, out var value)) return value;
        return SplitWords(key);
    }

    private static string SplitWords(string source)
    {
        if (string.IsNullOrEmpty(source)) return source;
        var parts = new List<string>();
        var start = 0;
        for (var i = 1; i < source.Length; i++)
        {
            if (!char.IsLetter(source[i]) || char.IsUpper(source[i]) &&
                (char.IsLower(source[i - 1]) || i + 1 < source.Length && char.IsLower(source[i + 1])))
            {
                if (i > start) parts.Add(source[start..i]);
                start = i;
            }
        }
        if (start < source.Length) parts.Add(source[start..]);
        return string.Join(" ", parts);
    }
}
