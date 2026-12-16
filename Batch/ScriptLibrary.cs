using System.Net.Http.Json;
using System.Text;
using Magic.Demo.Core;

namespace Magic.Demo.Batch;

public sealed class ScriptLibrary
{
    private const string Root = "demo/Script/";
    public const string OverrideRoot = "Script/";
    private readonly HttpClient http;
    private readonly VirtualFileSystem vfs;
    private List<ScriptParameter>? scripts;

    public ScriptLibrary(HttpClient http, VirtualFileSystem vfs)
    {
        this.http = http;
        this.vfs = vfs;
    }

    public async Task<IReadOnlyList<ScriptParameter>> GetScriptsAsync(CancellationToken ct = default)
    {
        if (scripts is not null) return scripts;
        var files = await http.GetFromJsonAsync<string[]>("demo/script-manifest.json", ct) ?? [];
        var result = new List<ScriptParameter>();
        foreach (var file in files)
        {
            if (!file.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)) continue;
            var parameter = await LoadParameterAsync(file, ct);
            if (parameter is not null) result.Add(parameter);
        }
        foreach (var file in files.Where(x => x.StartsWith("DesktopPage.", StringComparison.Ordinal) && x.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)))
        {
            var name = Path.GetFileNameWithoutExtension(file)["DesktopPage.".Length..];
            result.Add(new ScriptParameter
            {
                Path = file,
                FileName = Path.GetFileName(file),
                Name = name,
                Kind = ScriptKind.Template,
                Description = "将桌面布局模板写入 Magic/Views/DesktopPage.xaml"
            });
        }
        scripts = result.OrderBy(x => x.Kind).ThenBy(x => x.FileName).ToList();
        return scripts;
    }

    public async Task<ScriptParameter?> LoadParameterAsync(string file, CancellationToken ct = default)
    {
        var fileName = Path.GetFileName(file);
        var typeText = fileName.Split('.', 2).FirstOrDefault() ?? "";
        if (!Enum.TryParse<ScriptKind>(typeText, ignoreCase: true, out var kind) || kind == ScriptKind.None) return null;
        var source = await GetSourceAsync(file, ct);
        var firstLine = source.Replace("\r\n", "\n").Split('\n').FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.TrimStart('\uFEFF') ?? "";
        var args = firstLine.StartsWith("::") ? firstLine[2..] : "";
        var parameter = new ScriptParameter
        {
            Path = file,
            FileName = fileName,
            Name = fileName.Split('.', 2).Last()[..^4],
            Kind = kind,
            Description = Describe(kind, fileName)
        };
        switch (kind)
        {
            case ScriptKind.Check:
                parameter.CheckOptions = args.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(value =>
                    {
                        var split = value.Split(':', 2, StringSplitOptions.TrimEntries);
                        var actual = split.Length == 2 ? split[1] : split[0];
                        return new CheckOption { Label = split[0], Value = actual, IsChecked = true };
                    }).ToList();
                break;
            case ScriptKind.Date:
                if (DateTime.TryParse(args, out var date)) parameter.Date = date;
                break;
            case ScriptKind.Edit:
                parameter.Text = args;
                break;
            case ScriptKind.Upload:
                foreach (var part in args.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var split = part.Split(':', 2, StringSplitOptions.TrimEntries);
                    if (split.Length != 2) continue;
                    switch (split[0])
                    {
                        case "Label": parameter.Upload.Label = split[1]; break;
                        case "Size": if (long.TryParse(split[1], out var size)) parameter.Upload.Size = size; break;
                        case "ContentType": parameter.Upload.ContentType = split[1]; break;
                        case "Path": parameter.Upload.Path = split[1]; break;
                    }
                }
                break;
        }
        return parameter;
    }

    public async Task<string> GetSourceAsync(string file, CancellationToken ct = default)
    {
        var relative = NormalizeRelativePath(file);
        if (vfs.TryReadText(OverrideRoot + relative, out var overridden)) return overridden ?? "";
        return await http.GetStringAsync(Root + string.Join('/', relative.Split('/').Select(Uri.EscapeDataString)), ct);
    }

    /// <summary>Stores an edited C# sample at Script/xxx; GetSourceAsync gives this path priority.</summary>
    public void SaveSourceOverride(string file, string source)
        => vfs.WriteIfChanged(OverrideRoot + NormalizeRelativePath(file), source);

    public bool RestoreOriginalSource(string file)
        => vfs.Delete(OverrideRoot + NormalizeRelativePath(file));

    public bool HasSourceOverride(string file)
        => vfs.Contains(OverrideRoot + NormalizeRelativePath(file));

    public static string NormalizeRelativePath(string file)
    {
        var path = VirtualFileSystem.NormalizePath(file);
        if (path.StartsWith("demo/Script/", StringComparison.OrdinalIgnoreCase))
            path = path["demo/Script/".Length..];
        else if (path.StartsWith(OverrideRoot, StringComparison.OrdinalIgnoreCase))
            path = path[OverrideRoot.Length..];
        return path.TrimStart('/');
    }

    public async Task<BatchExecutionResult> ExecuteAsync(ScriptParameter parameter, BatchInterpreter interpreter, CancellationToken ct = default)
    {
        if (parameter.Kind == ScriptKind.Template)
        {
            var source = await GetSourceAsync(parameter.Path, ct);
            // Template installation is a file copy in the original Build.json flow, not a .bat replace.
            var changed = interpreter.InstallTemplate(source);
            return new BatchExecutionResult
            {
                Success = true,
                Changed = changed,
                ChangedFiles = changed ? [DemoConfigService.DesktopTemplatePath] : [],
                Logs =
                [
                    new BatchLogLine { Script = parameter.FileName, Message = $"复制模板 {parameter.Path} → {DemoConfigService.DesktopTemplatePath}", Level = changed ? "success" : "info" },
                    new BatchLogLine { Script = parameter.FileName, Message = changed ? "桌面布局已发布。" : "模板未变化。", Level = "info" }
                ]
            };
        }
        var script = await GetSourceAsync(parameter.Path, ct);
        return await interpreter.ExecuteAsync(parameter, script, cancellationToken: ct);
    }

    private static string Describe(ScriptKind kind, string file) => kind switch
    {
        ScriptKind.Auto => "无参数开关，执行原始替换命令",
        ScriptKind.Check => "选择需要写入配置的模块",
        ScriptKind.Date => "设置系统到期日期",
        ScriptKind.Edit => "替换各语言版权 / 公司名称",
        ScriptKind.Upload => "上传本地图片并写入虚拟资源路径",
        _ => file
    };
}

public static class TemplateInstallerExtensions
{
    public static bool InstallTemplate(this BatchInterpreter interpreter, string source)
        => interpreter.InstallTemplateCore(source);
}
