using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Magic.Demo.Core;

namespace Magic.Demo.Batch;

/// <summary>
/// Interprets the restricted command subset used by Script/*.bat. It intentionally has no process,
/// shell, filesystem or network access: all PowerShell replacements operate on the VFS.
/// </summary>
public sealed partial class BatchInterpreter
{
    private readonly VirtualFileSystem vfs;

    public BatchInterpreter(VirtualFileSystem vfs) => this.vfs = vfs;

    public async Task<BatchExecutionResult> ExecuteAsync(
        ScriptParameter script,
        string source,
        string scriptRoot = "Script/",
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() => Execute(script, source, scriptRoot, cancellationToken), cancellationToken);
    }

    public bool InstallTemplateCore(string source)
        => vfs.WriteIfChanged(DemoConfigService.DesktopTemplatePath, source);

    public BatchExecutionResult Execute(ScriptParameter script, string source, string scriptRoot = "Script/", CancellationToken cancellationToken = default)
    {
        var result = new BatchExecutionResult { Success = true };
        void Log(string message, string level = "info") => result.Logs.Add(new BatchLogLine { Message = message, Level = level, Script = script.FileName });
        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["~dp0"] = scriptRoot.TrimEnd('/') + "/",
            ["1"] = script.Arguments,
            ["ModuleText"] = script.Arguments,
            ["DateText"] = script.Kind == ScriptKind.Date ? script.Date.ToString("yyyy-MM-dd") : script.Text,
            ["SrcDir"] = "../Magic/"
        };

        if (script.Kind == ScriptKind.Upload)
        {
            ExecuteUpload(script, result, Log);
            return result;
        }

        try
        {
            // Decode both normal UTF-8 and the GB18030-authored enterprise scripts. The browser only
            // receives the decoded string from ScriptLibrary; this BOM handling preserves first-line metadata.
            var lines = source.Replace("\r\n", "\n").Split('\n');
            var gotoEof = false;
            for (var i = 0; i < lines.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (gotoEof) break;
                var raw = lines[i].Trim();
                if (raw.Length == 0 || raw.StartsWith("::") || raw.StartsWith("REM ", StringComparison.OrdinalIgnoreCase)) continue;
                var command = Expand(raw, vars);
                if (command.StartsWith("@ECHO", StringComparison.OrdinalIgnoreCase) || command.StartsWith("CHCP", StringComparison.OrdinalIgnoreCase)) continue;
                if (command.StartsWith("PAUSE", StringComparison.OrdinalIgnoreCase))
                {
                    Log("PAUSE：演示环境自动继续。", "muted");
                    continue;
                }
                if (command.StartsWith("GOTO :EOF", StringComparison.OrdinalIgnoreCase))
                {
                    Log("GOTO :EOF：结束当前脚本。", "muted");
                    break;
                }
                if (command.StartsWith("IF ", StringComparison.OrdinalIgnoreCase))
                {
                    var match = IfRegex().Match(command);
                    if (match.Success)
                    {
                        var equal = string.Equals(match.Groups[1].Value, match.Groups[2].Value, StringComparison.OrdinalIgnoreCase);
                        var negate = command.Contains(" NOT ", StringComparison.OrdinalIgnoreCase);
                        var condition = negate ? !equal : equal;
                        var body = match.Groups[3].Value.Trim();
                        if (!condition)
                        {
                            Log("IF 条件不成立，跳过同行命令。", "muted");
                            continue;
                        }
                        if (body.Contains("GOTO :EOF", StringComparison.OrdinalIgnoreCase))
                        {
                            Log("参数为空，脚本请求退出。", "warning");
                            break;
                        }
                        if (body.Contains("ECHO", StringComparison.OrdinalIgnoreCase))
                            Log(body[(body.IndexOf("ECHO", StringComparison.OrdinalIgnoreCase) + 4)..].Trim(), "warning");
                        continue;
                    }
                }
                if (command.StartsWith("SET ", StringComparison.OrdinalIgnoreCase))
                {
                    var assignment = command[4..];
                    var separator = assignment.IndexOf('=');
                    if (separator <= 0) continue;
                    var name = assignment[..separator].Trim();
                    var value = assignment[(separator + 1)..].Trim();
                    vars[name] = value;
                    Log($"SET {name}={value}", "muted");
                    continue;
                }
                if (command.StartsWith("POWERSHELL", StringComparison.OrdinalIgnoreCase))
                {
                    var ps = Expand(ExtractPowerShell(command), vars);
                    ExecutePowerShell(ps, vars, result, Log);
                    continue;
                }
                Log($"未识别的命令已忽略：{Truncate(command, 160)}", "warning");
            }
            result.Changed = result.ChangedFiles.Count > 0;
            Log(result.Changed ? $"执行完成，{result.ChangedFiles.Count} 个文件发生变化。" : "执行完成，配置未更改。", result.Changed ? "success" : "info");
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.Error = ex.Message;
            Log(ex.Message, "error");
        }
        return result;
    }

    private void ExecuteUpload(ScriptParameter script, BatchExecutionResult result, Action<string, string> log)
    {
        var path = script.Upload.Path;
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("上传脚本缺少 Path 元数据。");
        if (string.IsNullOrWhiteSpace(script.UploadDataUrl))
        {
            result.Success = false;
            result.Error = "请先选择要上传的图片。";
            log(result.Error, "error");
            return;
        }
        if (script.UploadSize > script.Upload.Size)
            throw new InvalidDataException($"图片大小 {script.UploadSize} 字节超过限制 {script.Upload.Size} 字节。");
        vfs.WriteData(path, script.UploadDataUrl);
        result.Changed = true;
        result.ChangedFiles.Add(VirtualFileSystem.NormalizePath(path));
        log($"已上传 {script.UploadFileName} → {path}（{script.UploadSize:N0} 字节）", "success");
        log("虚拟资源已发布，相关页面已刷新。", "muted");
    }

    private void ExecutePowerShell(string ps, Dictionary<string, string> vars, BatchExecutionResult result, Action<string, string> log)
    {
        ps = ps.Trim();
        // $splits = '%ModuleText%'.Split(', ', [StringSplitOptions]::RemoveEmptyEntries);
        // $joins = $splits -join ';'; $platforms = '<...>' + $joins + '</...>';
        if (ps.Contains("$platforms", StringComparison.OrdinalIgnoreCase))
        {
            var target = ReadTarget(ps);
            var module = vars.GetValueOrDefault("ModuleText", "");
            var splits = module.Split(", ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (splits.Length == 1 && splits[0].Contains(','))
                splits = splits[0].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var joins = string.Join(';', splits);
            ps = ReplacePowerShellVariableAssignment(ps, "$platforms", "<_MagicPlatforms>" + joins + "</_MagicPlatforms>");
            ps = Regex.Replace(ps, @"\$splits\s*=\s*'.*?'\.Split\([^;]+;", "");
            ps = Regex.Replace(ps, @"\$joins\s*=\s*\$splits\s*-join\s*';';", "");
        }

        var patternExpression = @"(?<pattern>'(?:[^']|'')*'|""(?:[^""]|"""")*"")";
        var replace = Regex.Match(ps, @"Get-Content\s+(?:-Path\s+)?'(?<path>[^']+)'[\s\S]*?-(?<case>c?replace)\s+" + patternExpression + @"\s*,\s*(?<replacement>[\s\S]*?)\s*\|\s*Set-Content", RegexOptions.IgnoreCase);
        if (!replace.Success)
        {
            log("无法解析 PowerShell 替换语句，已安全跳过。", "warning");
            return;
        }

        var targetPath = VirtualFileSystem.NormalizePath(Expand(Unquote(replace.Groups["path"].Value), vars));
        var pattern = ParsePowerShellString(replace.Groups["pattern"].Value, vars);
        var replacementExpression = replace.Groups["replacement"].Value.Trim();
        replacementExpression = Regex.Replace(replacementExpression, @"^\$platforms\s*$", "'<_MagicPlatforms>" + vars.GetValueOrDefault("ModuleText", "").Replace(", ", ";") + "</_MagicPlatforms>'", RegexOptions.IgnoreCase);
        var replacement = ParsePowerShellString(replacementExpression, vars, replacement: true);
        replacement = Regex.Replace(replacement, "`r`n|`n", "\n");
        replacement = replacement.Replace("^", "");

        if (!vfs.TryReadText(targetPath, out var content))
        {
            log($"目标不存在：{targetPath}", "error");
            result.Success = false;
            result.Error = $"虚拟文件不存在：{targetPath}";
            return;
        }

        var options = RegexOptions.Multiline;
        if (!replace.Groups["case"].Value.Equals("creplace", StringComparison.OrdinalIgnoreCase))
            options |= RegexOptions.IgnoreCase;
        // PowerShell -replace is not anchored unless the script says so; preserve its regex syntax.
        try
        {
            var newContent = Regex.Replace(content, pattern, replacement, options);
            if (newContent == content)
            {
                log($"未命中：{Path.GetFileName(targetPath)}", "muted");
                return;
            }
            if (vfs.WriteIfChanged(targetPath, newContent))
            {
                result.ChangedFiles.Add(targetPath);
                log($"已更新 {targetPath}", "success");
            }
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException($"正则表达式无效：{pattern}；{ex.Message}", ex);
        }
    }

    private static string ReadTarget(string ps)
    {
        var match = Regex.Match(ps, @"Get-Content\s+(?:-Path\s+)?'([^']+)'");
        return match.Success ? match.Groups[1].Value : "";
    }

    private static string ReplacePowerShellVariableAssignment(string ps, string name, string value)
    {
        // The final replacement expression is $platforms; inline a quoted literal while retaining pipeline.
        return Regex.Replace(ps, @"(?<prefix>-replace\s+'.*?'\s*,\s*)\$platforms", "${prefix}'" + value + "'", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    }

    private static string ExtractPowerShell(string command)
    {
        var index = command.IndexOf("-Command", StringComparison.OrdinalIgnoreCase);
        if (index < 0) return command;
        var text = command[(index + 8)..].Trim();
        if (text.StartsWith('"') && text.EndsWith('"') && text.Length >= 2)
        {
            text = text[1..^1];
        }
        // Keep inner quote escaping for ParsePowerShellString; only CMD caret escapes are universal.
        text = text.Replace("^<", "<").Replace("^>", ">").Replace("^|", "|");
        return text;
    }

    private string Expand(string text, Dictionary<string, string> vars)
    {
        text = text.Replace("%~dp0", vars.GetValueOrDefault("~dp0", "Script/"), StringComparison.OrdinalIgnoreCase);
        text = Regex.Replace(text, @"%~?(\d+|[A-Za-z_][A-Za-z0-9_]*)%?", match =>
        {
            // Named variables require closing '%'; batch arguments such as %1 and %~1 do not.
            var hasClosingPercent = match.Value.EndsWith('%') && match.Value.Length > 1;
            if (!char.IsDigit(match.Groups[1].Value[0]) && !hasClosingPercent) return match.Value;
            var key = match.Groups[1].Value;
            return vars.TryGetValue(key, out var value) ? value : match.Value;
        }, RegexOptions.IgnoreCase);
        return text;
    }

    private static string Unquote(string value)
    {
        value = value.Trim();
        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'') return value[1..^1].Replace("''", "'");
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') return value[1..^1].Replace("\"\"", "\"");
        return value;
    }

    private static string ParsePowerShellString(string expression, Dictionary<string, string> vars, bool replacement = false)
    {
        expression = expression.Trim().TrimEnd(')');
        if (replacement && expression.StartsWith("\\\"", StringComparison.Ordinal))
        {
            // CMD form: \"<RadioButton Content=\"\"...\"\"`r`n... IsVisible=\"\"True\"\"^\"
            // The first and last escaped quotes delimit the PowerShell replacement string.
            var raw = expression;
            if (raw.EndsWith("\\\"", StringComparison.Ordinal) && raw.Length >= 4) raw = raw[2..^2];
            else raw = raw[2..];
            return raw.Replace("\\\"", "\"").Replace("\"\"", "\"").Replace("^", "")
                .Replace("`r`n", "\r\n").Replace("`n", "\n").Replace("`t", "\t");
        }
        if (expression.StartsWith('\'') || expression.StartsWith('"'))
        {
            var quote = expression[0];
            var sb = new StringBuilder();
            for (var i = 1; i < expression.Length; i++)
            {
                var c = expression[i];
                // CMD passes \" inside single-quoted PowerShell replacements to represent a literal quote.
                if (c == '\\' && i + 1 < expression.Length && expression[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                    continue;
                }
                if (c == quote)
                {
                    if (i + 1 < expression.Length && expression[i + 1] == quote) { sb.Append(quote); i++; continue; }
                    break;
                }
                if (c == '`' && i + 1 < expression.Length)
                {
                    var next = expression[++i];
                    sb.Append(next switch { 'r' => '\r', 'n' => '\n', 't' => '\t', _ => next });
                    continue;
                }
                sb.Append(c);
            }
            var value = sb.ToString();
            value = Regex.Replace(value, @"%([A-Za-z0-9_]+)%", m => vars.GetValueOrDefault(m.Groups[1].Value, m.Value), RegexOptions.IgnoreCase);
            return value;
        }
        return expression;
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length] + "…";

    [GeneratedRegex(@"IF\s+\[([^\]]*)\]==\[([^\]]*)\]\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex IfRegex();
}
