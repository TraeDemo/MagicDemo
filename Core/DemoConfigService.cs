using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Magic.Demo.Batch;

namespace Magic.Demo.Core;

public sealed class DemoConfigService
{
    public const string PropsPath = "Magic/Directory.Build.props";
    public const string SettingPath = ".magicSetting/Sys/Setting.json";
    public const string SettingViewPath = "Magic/Views/SettingPage.xaml";
    public const string LoginPath = "Magic/Views/LoginPage.xaml";
    public const string SettingViewModelPath = "Magic/ViewModels/SettingViewModel.cs";
    public const string RemoteServicePath = "Magic/ViewModels/RemoteService.cs";
    public const string LanguageRoot = "Magic/Resources/Language/";
    public const string DesktopTemplatePath = "Magic/Views/DesktopPage.xaml";

    private readonly VirtualFileSystem vfs;
    private readonly object gate = new();
    private DemoConfiguration current = new();
    private JsonDocument? settingDocument;

    public DemoConfigService(VirtualFileSystem vfs)
    {
        this.vfs = vfs;
        vfs.Changed += (_, _) => Refresh();
        Refresh();
    }

    public DemoConfiguration Current
    {
        get { lock (gate) return current; }
    }

    public JsonElement SettingRoot
    {
        get
        {
            lock (gate)
            {
                // Refresh disposes the previous document; callers may retain this element during rendering.
                if (settingDocument is not null) return settingDocument.RootElement.Clone();
            }
            using var doc = JsonDocument.Parse("{}");
            return doc.RootElement.Clone();
        }
    }

    public event EventHandler? Changed;

    public void Refresh()
    {
        var config = new DemoConfiguration();
        ReadProps(config);
        ReadSetting(config);
        ReadSettingView(config);
        ReadLanguages(config);
        ReadCodeFiles(config);
        config.LogoUrl = vfs.ReadData(@"Magic\Resources\Images\logo.png")
            ?? vfs.ReadData("Magic/Resources/Images/logo.png")
            ?? "images/logo.svg";
        config.BackgroundUrl = vfs.ReadData(@"Magic\Resources\Images\logo_splash.png")
            ?? vfs.ReadData("Magic/Resources/Images/logo_splash.png")
            ?? "images/background.svg";
        lock (gate) current = config;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ReadProps(DemoConfiguration config)
    {
        if (!vfs.TryReadText(PropsPath, out var xml) || string.IsNullOrWhiteSpace(xml)) return;
        try
        {
            var doc = XDocument.Parse(xml);
            string Value(string name) => doc.Descendants().FirstOrDefault(x => x.Name.LocalName == name)?.Value.Trim() ?? "";
            config.Platforms = Value("_MagicPlatforms").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            config.EnableDemo = Bool(Value("Enable_Demo"));
            config.EnableConsole = Bool(Value("Enable_Console"));
            config.EnableMultiline = Bool(Value("Enable_Multiline"));
            config.EnableSqlServer = Bool(Value("Enable_SQLServer"));
            config.EnableMySql = Bool(Value("Enable_MySQL"));
        }
        catch (System.Xml.XmlException)
        {
            config.Platforms = Regex.Match(xml, "<_MagicPlatforms>(.*?)</_MagicPlatforms>", RegexOptions.Singleline) is { Success: true } m
                ? m.Groups[1].Value.Split(';') : [];
            config.EnableDemo = Regex.IsMatch(xml, @"<Enable_Demo>\s*true", RegexOptions.IgnoreCase);
            config.EnableConsole = Regex.IsMatch(xml, @"<Enable_Console>\s*true", RegexOptions.IgnoreCase);
            config.EnableMultiline = Regex.IsMatch(xml, @"<Enable_Multiline>\s*true", RegexOptions.IgnoreCase);
            config.EnableSqlServer = Regex.IsMatch(xml, @"<Enable_SQLServer>\s*true", RegexOptions.IgnoreCase);
            config.EnableMySql = Regex.IsMatch(xml, @"<Enable_MySQL>\s*true", RegexOptions.IgnoreCase);
        }
    }

    private static bool Bool(string value) => bool.TryParse(value, out var result) && result;

    private void ReadSetting(DemoConfiguration config)
    {
        if (!vfs.TryReadText(SettingPath, out var json)) return;
        try
        {
            var doc = JsonDocument.Parse(json);
            lock (gate)
            {
                settingDocument?.Dispose();
                settingDocument = doc;
            }
            var root = doc.RootElement;
            config.ExpirationTime = GetString(root, "ExpirationTime");
            config.StationNum = GetInt(root, "StationNum", 2);
            config.Volume = GetInt(root, "Volume", 1);
            config.Lingo = GetInt(root, "Lingo", 0);
            config.IsSaveOK = GetBool(root, "IsSaveOK", true);
            config.IsSaveNG = GetBool(root, "IsSaveNG", true);
            config.ShowReport = config.IsSaveOK || config.IsSaveNG;
            config.StartMode = ReadStartMode(root);
            if (root.TryGetProperty("RemoteCtrlPara", out var remote))
                config.ShowRemote = GetBool(remote, "ShowRemotePage", true);
        }
        catch (JsonException)
        {
            config.ExpirationTime = Regex.Match(json, @"""ExpirationTime""\s*:\s*""([^""]+)""") is { Success: true } m ? m.Groups[1].Value : "";
        }
    }

    private static string GetString(JsonElement e, string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";
    private static int GetInt(JsonElement e, string name, int fallback) => e.TryGetProperty(name, out var p) && p.TryGetInt32(out var value) ? value : fallback;
    private static bool GetBool(JsonElement e, string name, bool fallback) => e.TryGetProperty(name, out var p) && (p.ValueKind == JsonValueKind.True || p.ValueKind == JsonValueKind.False) ? p.GetBoolean() : fallback;

    private static string ReadStartMode(JsonElement root)
    {
        if (!root.TryGetProperty("StartMode", out var value)) return "Panel";
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()?.Trim();
            if (int.TryParse(text, out var numeric)) return StartModeName(numeric);
            return NormalizeStartModeName(text);
        }
        return value.TryGetInt32(out var mode) ? StartModeName(mode) : "Panel";
    }

    public static string StartModeName(int mode) => mode switch
    {
        1 => "Panel",
        2 => "Button",
        4 => "PLC",
        256 => "Barcode",
        512 => "Interface",
        1024 => "Remote",
        _ => "Panel"
    };

    public static int StartModeValue(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        "panel" or "1" => 1,
        "button" or "2" => 2,
        "plc" or "4" => 4,
        "barcode" or "256" => 256,
        "interface" or "512" => 512,
        "remote" or "1024" => 1024,
        _ => 1
    };

    private static string NormalizeStartModeName(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        "button" => "Button",
        "plc" => "PLC",
        "barcode" => "Barcode",
        "interface" => "Interface",
        "remote" => "Remote",
        _ => "Panel"
    };

    private void ReadSettingView(DemoConfiguration config)
    {
        if (!vfs.TryReadText(SettingViewPath, out var xaml)) return;
        var sqlOption = IsRadioEnabled(xaml, "SQLServer");
        var mySqlOption = IsRadioEnabled(xaml, "MySQL");
        var webOption = IsRadioEnabled(xaml, "REST_API");
        config.EnableMySql = mySqlOption;
        config.WebServiceEnabled = webOption;
        config.InterfaceStartVisible = IsInterfaceStartEnabled(xaml);
        config.DataFormat = sqlOption ? "SQLServer" : mySqlOption ? "MySQL" : webOption ? "REST_API" : "None";
    }

    private static readonly Regex XamlCommentOrRadio = new(
        @"<!--[\s\S]*?-->|<RadioButton\b[^>]*(?:/>|>[\s\S]*?</RadioButton>)",
        RegexOptions.Compiled);

    private static readonly Regex RadioElement = new(
        @"<RadioButton\b[^>]*(?:/>|>[\s\S]*?</RadioButton>)",
        RegexOptions.Compiled);

    /// <summary>Enables or comments out a complete data-format RadioButton in SettingPage.xaml.</summary>
    public void SetRadioEnabled(string content, string enumName, bool enabled)
    {
        if (!vfs.TryReadText(SettingViewPath, out var xaml)) return;
        var updated = XamlCommentOrRadio.Replace(xaml, match =>
        {
            var token = match.Value;
            if (!IsTargetRadio(token, content, enumName)) return token;
            var commented = token.StartsWith("<!--", StringComparison.Ordinal);
            if (enabled == !commented) return token;

            if (!enabled) return "<!--" + token + "-->";

            // A normal radio comment contains exactly one element. If a comment groups several
            // elements, split it so only the requested RadioButton becomes active.
            var inner = token["<!--".Length..^"-->".Length];
            var radio = RadioElement.Matches(inner).Cast<Match>()
                .FirstOrDefault(m => IsTargetRadio(m.Value, content, enumName));
            if (radio is null) return token;
            var before = inner[..radio.Index];
            var after = inner[(radio.Index + radio.Length)..];
            var replacement = radio.Value;
            if (!string.IsNullOrWhiteSpace(before)) replacement = "<!--" + before + "-->" + replacement;
            if (!string.IsNullOrWhiteSpace(after)) replacement += "<!--" + after + "-->";
            return replacement;
        });
        vfs.WriteIfChanged(SettingViewPath, updated);
    }

    private static bool IsTargetRadio(string token, string content, string enumName)
    {
        if (!token.Contains("DataFormat." + enumName, StringComparison.Ordinal)) return false;
        return Regex.IsMatch(token, $@"Content\s*=\s*""{Regex.Escape(content)}""");
    }

    private static bool IsRadioEnabled(string xaml, string enumName)
    {
        foreach (Match match in XamlCommentOrRadio.Matches(xaml))
        {
            var token = match.Value;
            if (!token.Contains("DataFormat." + enumName, StringComparison.Ordinal) ||
                !token.Contains("<RadioButton", StringComparison.Ordinal)) continue;
            if (!token.StartsWith("<!--", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static bool IsInterfaceStartEnabled(string xaml)
    {
        var match = Regex.Match(xaml, @"Content=""\{StaticResource Interface\}""[\s\S]{0,500}?IsVisible=""(?<value>[^""]*)""");
        if (!match.Success) return true;
        var value = match.Groups["value"].Value;
        return value.Equals("True", StringComparison.OrdinalIgnoreCase);
    }

    private void ReadLanguages(DemoConfiguration config)
    {
        config.CopyrightZh = ReadCopyright("Zh-Hans.xaml", "Copyright", config.CopyrightZh);
        config.CopyrightZhHant = ReadCopyright("Zh-Hant.xaml", "Copyright", "版權所有");
        config.CopyrightEn = ReadCopyright("En-GB.xaml", "Copyright", "All rights reserved");
        if (vfs.TryReadText(LoginPath, out var login))
            config.EnterpriseLogo = login.Contains("Source=\"logo.png\"", StringComparison.OrdinalIgnoreCase);
    }

    private string ReadCopyright(string file, string key, string fallback)
    {
        if (!vfs.TryReadText(LanguageRoot + file, out var xaml)) return fallback;
        var match = Regex.Match(xaml, @"<x:String\s+x:Key=""" + key + @""">(.*?)</x:String>", RegexOptions.Singleline);
        return match.Success ? System.Net.WebUtility.HtmlDecode(match.Groups[1].Value.Trim()) : fallback;
    }

    private void ReadCodeFiles(DemoConfiguration config)
    {
        if (vfs.TryReadText(SettingViewModelPath, out var vm))
            config.AutoRunOpen = Regex.IsMatch(vm, @"IsAutoRunVisible\s*=>\s*true");
        if (vfs.TryReadText(RemoteServicePath, out var remote))
        {
            var match = Regex.Match(remote, @"RemoteModule[^\n]*\[(?<modules>[^\]]*)\]");
            if (match.Success) config.RemoteProtocols = match.Groups["modules"].Value.Trim();
        }
        if (vfs.TryReadText(DesktopTemplatePath, out var desktop))
        {
            if (desktop.Contains("GridItemsLayout", StringComparison.Ordinal)) config.DesktopLayout = "网格视图";
            else if (desktop.Contains("SelectedItem", StringComparison.Ordinal) && desktop.Contains("VisibleResultItems", StringComparison.Ordinal)) config.DesktopLayout = "多行视图";
            else if (desktop.Contains("VisibleSetValue", StringComparison.Ordinal)) config.DesktopLayout = "多行视图";
            else config.DesktopLayout = "列表视图";
        }
    }

    public string Copyright => Current.Lingo switch
    {
        1 => Current.CopyrightEn,
        2 => Current.CopyrightZhHant,
        _ => Current.CopyrightZh
    };

    public string T(string key)
    {
        var file = Current.Lingo switch
        {
            1 => "En-GB.xaml",
            2 => "Zh-Hant.xaml",
            3 => "Ja-Jp.xaml",
            _ => "Zh-Hans.xaml"
        };
        if (!vfs.TryReadText(LanguageRoot + file, out var xaml)) return Fallback(key);
        var match = Regex.Match(xaml, @"<x:String\s+x:Key=""" + Regex.Escape(key) + @""">(.*?)</x:String>", RegexOptions.Singleline);
        return match.Success ? System.Net.WebUtility.HtmlDecode(match.Groups[1].Value) : Fallback(key);
    }

    private static string Fallback(string key) => key switch
    {
        "Desktop" => "产品测试",
        "DeviceState" => "仪表状态",
        "ScriptDebug" => "脚本调试",
        "SysSet" => "系统设置",
        "Report" => "测试报告",
        "UserManage" => "用户管理",
        "TemplateManage" => "模板管理",
        "Remote" => "远程控制",
        "DocEdit" => "程序编辑",
        "DocManage" => "程序管理",
        "SysOffset" => "系统校准",
        _ => key
    };

    public void UpdateSetting(string propertyName, JsonElement value)
    {
        if (!vfs.TryReadText(SettingPath, out var json)) return;
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var values = root.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
        values[propertyName] = value.Clone();
        var options = new JsonSerializerOptions { WriteIndented = false };
        var result = JsonSerializer.Serialize(values.ToDictionary(x => x.Key, x => x.Value), options);
        vfs.WriteIfChanged(SettingPath, result);
    }

    public void UpdateSettingValue(string propertyName, object value)
        => UpdateSetting(propertyName, JsonSerializer.SerializeToElement(value));

    public void UpdateNestedSetting(string section, string propertyName, object value)
    {
        if (!vfs.TryReadText(SettingPath, out var json)) return;
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var values = root.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
        if (root.TryGetProperty(section, out var sectionElement) && sectionElement.ValueKind == JsonValueKind.Object)
        {
            var nested = sectionElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
            nested[propertyName] = JsonSerializer.SerializeToElement(value);
            values[section] = JsonSerializer.SerializeToElement(nested);
        }
        else
        {
            values[section] = JsonSerializer.SerializeToElement(new Dictionary<string, object> { [propertyName] = value });
        }
        vfs.WriteIfChanged(SettingPath, JsonSerializer.Serialize(values));
    }

    public DateTime? ExpirationDate => DateTime.TryParse(Current.ExpirationTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date) ? date : null;
}
