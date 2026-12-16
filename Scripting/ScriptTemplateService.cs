using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Magic.Demo.Scripting;

public sealed class ScriptTemplate
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string? Readme { get; set; }
    public string? Group { get; set; }
    public string? Kind { get; set; }
    public string? Source { get; set; }

    [JsonIgnore]
    public string Key => System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>Reads the real C# samples copied under wwwroot/demo/Script.</summary>
public sealed class ScriptTemplateService
{
    private readonly HttpClient httpClient;
    private readonly ScriptCompiler compiler;
    private IReadOnlyList<ScriptTemplate>? templates;

    public ScriptTemplateService(HttpClient httpClient, ScriptCompiler compiler)
    {
        this.httpClient = httpClient;
        this.compiler = compiler;
    }

    public async Task<IReadOnlyList<ScriptTemplate>> GetTemplatesAsync(CancellationToken cancellationToken = default)
    {
        if (templates is not null) return templates;
        var list = new List<ScriptTemplate>();
        try
        {
            var configured = await httpClient.GetFromJsonAsync<List<ScriptTemplate>>(
                ScriptCompiler.DefaultScriptPath + "TestItem.json",
                cancellationToken);
            if (configured is not null) list.AddRange(configured);
        }
        catch (HttpRequestException)
        {
            // The built-in manifest below still allows direct sample loading.
        }

        foreach (var sample in BuiltInSamples.Where(sample => list.All(item => !SamePath(item.Path, sample.Path))))
            list.Add(sample);

        templates = list;
        return templates;
    }

    public Task<string> GetSourceAsync(string path, CancellationToken cancellationToken = default)
        => compiler.GetScriptTextAsync(path, cancellationToken: cancellationToken);

    public async Task<ScriptTemplate> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        var all = await GetTemplatesAsync(cancellationToken);
        var template = all.FirstOrDefault(item => SamePath(item.Path, path))
            ?? BuiltInSamples.FirstOrDefault(item => SamePath(item.Path, path))
            ?? new ScriptTemplate { Name = System.IO.Path.GetFileNameWithoutExtension(path), Path = path };
        template.Source = await GetSourceAsync(path, cancellationToken);
        return template;
    }

    public static IReadOnlyList<ScriptTemplate> BuiltInSamples { get; } =
    [
        new() { Name = "自定义输入", Path = "Script/InputItem.cs", Group = "测试项", Kind = "Item" },
        new() { Name = "自定义输入(含上下限)", Path = "Script/InputItem_Limit.cs", Group = "测试项", Kind = "Item" },
        new() { Name = "环境温度-内置", Path = "Script/EnvTemp_Inner.cs", Group = "测试项", Kind = "Item" },
        new() { Name = "环境温度-NTC", Path = "Script/EnvTemp_NTC.cs", Group = "测试项", Kind = "Item" },
        new() { Name = "M4010-输出信号-常规", Path = "Script/SetSignal.常规.cs", Group = "设备信号", Kind = "SetSignal" },
        new() { Name = "M4010-输出信号-四工位独立", Path = "Script/SetSignal.四工位独立信号.cs", Group = "设备信号", Kind = "SetSignal" },
        new() { Name = "M4010-输出信号-独立开关量", Path = "Script/SetSignal.独立开关量.cs", Group = "设备信号", Kind = "SetSignal" },
        new() { Name = "M4010-输出信号-蜂鸣器", Path = "Script/SetSignal.蜂鸣器.cs", Group = "设备信号", Kind = "SetSignal" },
        new() { Name = "M4010-输入信号-常规", Path = "Script/GetSignal.常规.cs", Group = "设备信号", Kind = "GetSignal" },
        new() { Name = "M4010-输入信号-四工位独立启动", Path = "Script/GetSignal.四工位独立启动.cs", Group = "设备信号", Kind = "GetSignal" },
        new() { Name = "TH2810B LCR", Path = "Script/Device/TH2810B.cs", Group = "仪器", Kind = "Lcr" },
    ];

    private static bool SamePath(string left, string right)
        => string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path)
        => path.Replace('\\', '/').TrimStart('/').Replace("demo/Script/", string.Empty, StringComparison.OrdinalIgnoreCase);
}
