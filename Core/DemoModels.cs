using System.Text.Json.Serialization;

namespace Magic.Demo.Core;

public sealed class DemoOrder
{
    public string Id { get; set; } = "";
    public string Customer { get; set; } = "";
    public string ReviewNo { get; set; } = "";
    public string Product { get; set; } = "";
    public string Version { get; set; } = "";
    public string PackageName { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public string Status { get; set; } = "待配置";
    public string Platform { get; set; } = "";
    public List<string> RecommendedScripts { get; set; } = [];
}

public sealed class OrderSeed
{
    public List<DemoOrder> Orders { get; set; } = [];
}

[JsonConverter(typeof(JsonStringEnumConverter<ScriptKind>))]
public enum ScriptKind
{
    None,
    Auto,
    Check,
    Date,
    Edit,
    Upload,
    Template
}

public sealed class CheckOption
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
    public bool IsChecked { get; set; }
}

public sealed class UploadMetadata
{
    public string Label { get; set; } = "";
    public long Size { get; set; } = 1024 * 1024;
    public string ContentType { get; set; } = "image/png";
    public string Path { get; set; } = "";
}

public sealed class ScriptParameter
{
    public string Path { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Name { get; set; } = "";
    public ScriptKind Kind { get; set; }
    public string Description { get; set; } = "";
    public bool IsSelected { get; set; }
    public bool IsExpanded { get; set; }
    public string Text { get; set; } = "";
    public DateTime Date { get; set; } = new(2100, 12, 31);
    public List<CheckOption> CheckOptions { get; set; } = [];
    public UploadMetadata Upload { get; set; } = new();
    public string? UploadFileName { get; set; }
    public string? UploadDataUrl { get; set; }
    public long UploadSize { get; set; }
    public string? LastResult { get; set; }
    public bool LastSucceeded { get; set; }

    public string Arguments => Kind switch
    {
        ScriptKind.Check => string.Join(",", CheckOptions.Where(x => x.IsChecked).Select(x => x.Value)),
        ScriptKind.Date => Date.ToString("yyyy-MM-dd"),
        ScriptKind.Edit => Text,
        _ => ""
    };
}

public sealed class BatchLogLine
{
    public DateTimeOffset Time { get; init; } = DateTimeOffset.Now;
    public string Level { get; init; } = "info";
    public string Message { get; init; } = "";
    public string? Script { get; init; }
}

public sealed class BatchExecutionResult
{
    public bool Success { get; set; }
    public bool Changed { get; set; }
    public List<string> ChangedFiles { get; set; } = [];
    public List<BatchLogLine> Logs { get; set; } = [];
    public string? Error { get; set; }
}

public sealed class DemoConfiguration
{
    public string[] Platforms { get; set; } = [];
    public bool EnableDemo { get; set; }
    public bool EnableConsole { get; set; }
    public bool EnableMultiline { get; set; }
    public bool EnableSqlServer { get; set; }
    public bool EnableMySql { get; set; }
    public bool WebServiceEnabled { get; set; } = true;
    public bool EnterpriseLogo { get; set; } = true;
    public bool InterfaceStartVisible { get; set; } = true;
    public bool AutoRunOpen { get; set; }
    public bool ShowRemote { get; set; } = true;
    public bool ShowDocEdit { get; set; }
    public bool ShowDocManage { get; set; }
    public bool ShowReport { get; set; } = true;
    public bool IsSaveOK { get; set; } = true;
    public bool IsSaveNG { get; set; } = true;
    public bool ShowOffset { get; set; }
    public bool ShowSetting { get; set; } = true;
    public bool ShowAccount { get; set; }
    public string ExpirationTime { get; set; } = "";
    public int StationNum { get; set; } = 2;
    public int Volume { get; set; } = 1;
    public int Lingo { get; set; }
    public string CopyrightZh { get; set; } = "青岛海思伟创电子科技有限公司";
    public string CopyrightZhHant { get; set; } = "";
    public string CopyrightEn { get; set; } = "";
    public string LogoUrl { get; set; } = "images/logo.svg";
    public string BackgroundUrl { get; set; } = "images/background.svg";
    public string DesktopLayout { get; set; } = "网格视图";
    public string RemoteProtocols { get; set; } = "";
    public string DataFormat { get; set; } = "MySQL";
    public string StartMode { get; set; } = "Panel";
}

public sealed class TestDocumentItem
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "ACW";
    public bool Enabled { get; set; } = true;
    public bool IsParallel { get; set; }
    public string Setting { get; set; } = "";
    public string Unit { get; set; } = "kV / mA";
    public double Upper { get; set; } = 5;
    public double Lower { get; set; } = 0;
    public double Time { get; set; } = 5;
    public List<DocumentParameter> Parameters { get; set; } = [];
}

public sealed class DocumentParameter
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Value { get; set; } = "";
    public double? Min { get; set; }
    public double? Max { get; set; }
    public bool Readonly { get; set; }
    public bool IsBool { get; set; }
    public bool BoolValue { get; set; }
    public List<string> Options { get; set; } = [];
    public int SelectedIndex { get; set; }
}

public sealed class DocumentFileRecord
{
    public int ID { get; set; }
    public string Name { get; set; } = "";
    public string? MatchCode { get; set; }
    public DateTime LastWriteTime { get; set; } = DateTime.Now;
    public int ItemCount { get; set; }
}

public sealed class PersistedDemoState
{
    public Dictionary<string, string> TextFiles { get; set; } = [];
    public Dictionary<string, string> DataFiles { get; set; } = [];
    public List<TestDocumentItem>? Items { get; set; }
    public List<TestRecord> Records { get; set; } = [];
    public string? SelectedOrderId { get; set; }
    public string? DocName { get; set; }
    public string? ProductCode { get; set; }
}

public sealed class TestRecord
{
    public string Id { get; set; } = "";
    public DateTimeOffset Time { get; set; }
    public string OrderNo { get; set; } = "";
    public string ProductCode { get; set; } = "";
    public string Item { get; set; } = "";
    public string Result { get; set; } = "OK";
    public string MainValue { get; set; } = "";
    public string SubValue { get; set; } = "";
    public double Duration { get; set; }
}
