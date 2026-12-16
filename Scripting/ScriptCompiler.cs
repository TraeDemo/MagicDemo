using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Magic.Demo.Scripting;

public sealed record ScriptDiagnostic(string Id, string Severity, string Message, int Line, int Column, string Location)
{
    public bool IsError => Severity == "Error";

    public override string ToString()
        => $"{Severity} {Id} ({Location}:{Line}:{Column}): {Message}";
}

public sealed class ScriptCompileResult
{
    public bool Success { get; init; }
    public string AssemblyName { get; init; } = string.Empty;
    public byte[]? AssemblyBytes { get; init; }
    public IReadOnlyList<ScriptDiagnostic> Diagnostics { get; init; } = [];
    public IReadOnlyList<string> TypeNames { get; init; } = [];
    public Assembly? Assembly { get; init; }
    public Exception? LoadException { get; init; }

    public IEnumerable<ScriptDiagnostic> Errors => Diagnostics.Where(item => item.Severity == "Error");

    public string ToDiagnosticText() => string.Join(Environment.NewLine, Diagnostics.Select(item => item.ToString()));
}

public sealed class ReferenceLoadResult
{
    public List<MetadataReference> References { get; } = [];
    public List<ScriptDiagnostic> Diagnostics { get; } = [];
    public List<string> LoadedFiles { get; } = [];
    public List<string> MissingFiles { get; } = [];
}

/// <summary>
/// True Roslyn CSharpCompilation for browser WASM. Reference assemblies are downloaded as PE bytes
/// from demo/ref (never resolved through Assembly.Location).
/// </summary>
public sealed class ScriptCompiler
{
    public const string DefaultReferencePath = "demo/ref/";
    public const string DefaultScriptPath = "demo/Script/";

    // Required by the original ScriptViewModel using set, the scripts, and their base-class metadata.
    // The runtime may additionally supply every DLL listed in demo/ref/manifest.json.
    public static readonly IReadOnlyList<string> RequiredReferenceFiles =
    [
        "System.Runtime.dll",
        "netstandard.dll",
        "System.Collections.dll",
        "System.Collections.NonGeneric.dll",
        "System.ComponentModel.dll",
        "System.ComponentModel.Primitives.dll",
        "System.ComponentModel.TypeConverter.dll",
        "System.Console.dll",
        "System.Diagnostics.Debug.dll",
        "System.Diagnostics.DiagnosticSource.dll",
        "System.Drawing.Primitives.dll",
        "System.IO.dll",
        "System.IO.MemoryMappedFiles.dll",
        "System.Linq.dll",
        "System.Linq.Expressions.dll",
        "System.ObjectModel.dll",
        "System.Reflection.dll",
        "System.Reflection.Emit.dll",
        "System.Reflection.Emit.ILGeneration.dll",
        "System.Reflection.Primitives.dll",
        "System.Runtime.dll",
        "System.Runtime.Extensions.dll",
        "System.Runtime.InteropServices.dll",
        "System.Runtime.Numerics.dll",
        "System.Text.Encoding.Extensions.dll",
        "System.Text.Json.dll",
        "System.Text.RegularExpressions.dll",
        "System.Threading.dll",
        "System.Threading.Thread.dll",
        "Magic.Demo.dll",
    ];

    private static readonly string[] OriginalGlobalUsings =
    [
        "System",
        "System.IO",
        "System.Linq",
        "System.Collections.Generic",
        "System.Threading",
        "Magic",
        "Magic.Models.Common",
        "Magic.Models.TestItems",
        "Microsoft.Maui",
        "Microsoft.Maui.ApplicationModel",
        "Microsoft.Maui.Controls",
        "Microsoft.Maui.Devices",
        "Microsoft.Maui.Storage",
    ];

    private readonly HttpClient httpClient;
    private readonly Dictionary<string, byte[]> referenceCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object cacheLock = new();
    private int assemblySequence;

    public ScriptCompiler(HttpClient httpClient) => this.httpClient = httpClient;

    public static string GlobalUsingPreamble { get; } = BuildGlobalUsingPreamble();

    public static string BuildGlobalUsingPreamble(bool includeDeviceAlias = true)
    {
        var lines = OriginalGlobalUsings.Select(name => $"global using {name};").ToList();
        if (includeDeviceAlias) lines.Add("global using Device = Magic.Core.Device;");
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    public async Task<ReferenceLoadResult> LoadReferencesAsync(
        string basePath = DefaultReferencePath,
        IEnumerable<string>? additionalFiles = null,
        bool includeManifestFiles = true,
        CancellationToken cancellationToken = default)
    {
        var result = new ReferenceLoadResult();
        var files = new HashSet<string>(RequiredReferenceFiles, StringComparer.OrdinalIgnoreCase);
        if (additionalFiles is not null)
        {
            foreach (var file in additionalFiles) files.Add(Path.GetFileName(file));
        }

        if (includeManifestFiles)
        {
            try
            {
                var manifest = await GetStringAsync(Combine(basePath, "manifest.json"), cancellationToken);
                if (!string.IsNullOrWhiteSpace(manifest))
                {
                    using var document = System.Text.Json.JsonDocument.Parse(manifest);
                    if (document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var element in document.RootElement.EnumerateArray())
                        {
                            var name = element.ValueKind == System.Text.Json.JsonValueKind.String
                                ? element.GetString()
                                : element.TryGetProperty("file", out var file) ? file.GetString()
                                : element.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
                            if (!string.IsNullOrWhiteSpace(name)) files.Add(Path.GetFileName(name));
                        }
                    }
                }
            }
            catch (HttpRequestException)
            {
                // manifest.json is optional; the fixed set below is sufficient for the shim.
            }
            catch (System.Text.Json.JsonException ex)
            {
                result.Diagnostics.Add(new ScriptDiagnostic("REF002", "Warning", "Invalid demo/ref/manifest.json: " + ex.Message, 0, 0, "manifest.json"));
            }
        }

        // System.Windows.Input.ICommand is declared in System.ObjectModel in the .NET 11 ref pack.
        // Missing optional facades are warnings; missing core references are errors.
        foreach (var file in files.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var bytes = await GetReferenceBytesAsync(basePath, file, cancellationToken);
                var reference = MetadataReference.CreateFromStream(new MemoryStream(bytes, writable: false));
                result.References.Add(reference);
                result.LoadedFiles.Add(file);
            }
            catch (HttpRequestException ex)
            {
                result.MissingFiles.Add(file);
                var optional = file is "System.Windows.Input.dll" or "System.Reflection.Emit.dll"
                    or "System.Reflection.Emit.ILGeneration.dll" or "System.IO.MemoryMappedFiles.dll";
                var severity = optional ? "Warning" : "Error";
                result.Diagnostics.Add(new ScriptDiagnostic("REF001", severity, $"{file}: {ex.Message}", 0, 0, file));
            }
            catch (Exception ex)
            {
                result.MissingFiles.Add(file);
                result.Diagnostics.Add(new ScriptDiagnostic("REF003", "Error", $"{file}: {ex.Message}", 0, 0, file));
            }
        }

        return result;
    }

    /// <summary>
    /// Compiles a complete source file. If <paramref name="wrapAsGlobalUsings"/> is true, the original
    /// ScriptViewModel using block is injected as global usings before the user source.
    /// </summary>
    public async Task<ScriptCompileResult> CompileAsync(
        string source,
        string assemblyName = "Magic.UserScript",
        string basePath = DefaultReferencePath,
        IEnumerable<MetadataReference>? references = null,
        IEnumerable<string>? additionalReferenceFiles = null,
        bool wrapAsGlobalUsings = true,
        bool loadAssembly = true,
        CancellationToken cancellationToken = default)
    {
        var referenceResult = new ReferenceLoadResult();
        if (references is null)
        {
            referenceResult = await LoadReferencesAsync(basePath, additionalReferenceFiles, cancellationToken: cancellationToken);
        }
        else
        {
            referenceResult.References.AddRange(references);
        }

        var (syntaxTree, insertedLineCount) = CreateSyntaxTreeWithPreamble(source, wrapAsGlobalUsings);
        var compilation = CSharpCompilation.Create(
            $"{assemblyName}_{Interlocked.Increment(ref assemblySequence)}",
            [syntaxTree],
            referenceResult.References,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable,
                optimizationLevel: OptimizationLevel.Debug,
                allowUnsafe: true,
                concurrentBuild: false));

        using var peStream = new MemoryStream();
        using var pdbStream = new MemoryStream();
        var emitResult = compilation.Emit(peStream, pdbStream);
        var diagnostics = referenceResult.Diagnostics
            .Concat(emitResult.Diagnostics.Select(diagnostic => ToDiagnostic(diagnostic, insertedLineCount)))
            .ToList();

        if (!emitResult.Success)
        {
            return new ScriptCompileResult
            {
                Success = false,
                AssemblyName = compilation.AssemblyName ?? assemblyName,
                Diagnostics = diagnostics,
            };
        }

        var bytes = peStream.ToArray();
        Assembly? assembly = null;
        Exception? loadException = null;
        if (loadAssembly)
        {
            try
            {
                // PDB omitted intentionally: WASM does not require it for reflection execution.
                assembly = Assembly.Load(bytes);
            }
            catch (Exception ex)
            {
                loadException = ex;
                diagnostics.Add(new ScriptDiagnostic("LOAD001", "Error", ex.ToString(), 0, 0, assemblyName));
            }
        }

        var typeNames = assembly?.GetTypes().Select(type => type.FullName ?? type.Name).ToArray()
            ?? GetTypeNamesFromCompilation(compilation);

        return new ScriptCompileResult
        {
            Success = emitResult.Success && loadException is null,
            AssemblyName = compilation.AssemblyName ?? assemblyName,
            AssemblyBytes = bytes,
            Diagnostics = diagnostics,
            TypeNames = typeNames,
            Assembly = assembly,
            LoadException = loadException,
        };
    }

    public static SyntaxTree CreateSyntaxTree(string source, bool injectOriginalGlobalUsings = true)
        => CreateSyntaxTreeWithPreamble(source, injectOriginalGlobalUsings).Tree;

    /// <summary>
    /// Places source #define/#undef lines before injected global usings. C# requires those directives
    /// to precede the first token in the file. Returns the number of inserted lines for diagnostics.
    /// </summary>
    public static (SyntaxTree Tree, int InsertedLineCount) CreateSyntaxTreeWithPreamble(string source, bool injectOriginalGlobalUsings = true)
    {
        source = source.TrimStart('\uFEFF').Replace("\r\n", "\n");
        var lines = source.Split('\n');
        var directiveCount = 0;
        while (directiveCount < lines.Length)
        {
            var trimmed = lines[directiveCount].TrimStart();
            if (trimmed.StartsWith("#define ", StringComparison.Ordinal)
                || trimmed.StartsWith("#undef ", StringComparison.Ordinal))
            {
                directiveCount++;
                continue;
            }
            break;
        }

        var directives = directiveCount == 0 ? string.Empty : string.Join("\n", lines.Take(directiveCount)) + "\n";
        var remainder = string.Join("\n", lines.Skip(directiveCount));
        var preamble = injectOriginalGlobalUsings ? GlobalUsingPreamble.Replace("\r\n", "\n") : string.Empty;
        var combined = directives + preamble + remainder;
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var sourceText = SourceText.From(combined, encoding);
        var tree = CSharpSyntaxTree.ParseText(
            sourceText,
            new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: ["NETCOREAPP", "NET5_0_OR_GREATER", "NET11_0_OR_GREATER"]),
            "UserScript.cs");
        return (tree, preamble.Split('\n').Length - 1);
    }

    public async Task<string> GetScriptTextAsync(string relativePath, string scriptRoot = DefaultScriptPath, CancellationToken cancellationToken = default)
    {
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        if (normalized.StartsWith("Script/", StringComparison.OrdinalIgnoreCase))
            normalized = normalized["Script/".Length..];
        return await GetStringAsync(Combine(scriptRoot, normalized), cancellationToken);
    }

    public void ClearReferenceCache()
    {
        lock (cacheLock) referenceCache.Clear();
    }

    private async Task<byte[]> GetReferenceBytesAsync(string basePath, string file, CancellationToken cancellationToken)
    {
        lock (cacheLock)
        {
            if (referenceCache.TryGetValue(file, out var cached)) return cached;
        }

        var bytes = await httpClient.GetByteArrayAsync(Combine(basePath, file), cancellationToken);
        lock (cacheLock) referenceCache[file] = bytes;
        return bytes;
    }

    private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        => await httpClient.GetStringAsync(url, cancellationToken);

    private static string Combine(string basePath, string file)
        => basePath.TrimEnd('/') + "/" + file.TrimStart('/');

    private static IReadOnlyList<string> GetTypeNamesFromCompilation(Compilation compilation)
    {
        var names = new List<string>();
        foreach (var tree in compilation.SyntaxTrees)
        {
            var root = tree.GetRoot();
            foreach (var declaration in root.DescendantNodesAndSelf().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>())
            {
                var name = declaration.Identifier.Text;
                var namespaceName = declaration.Ancestors().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();
                names.Add(string.IsNullOrEmpty(namespaceName) ? name : namespaceName + "." + name);
            }
        }
        return names;
    }

    private static ScriptDiagnostic ToDiagnostic(Diagnostic diagnostic, int preambleLineCount)
    {
        var lineSpan = diagnostic.Location.GetLineSpan();
        var path = lineSpan.Path;
        var line = lineSpan.StartLinePosition.Line + 1;
        var column = lineSpan.StartLinePosition.Character + 1;
        if (path == "UserScript.cs" && line > preambleLineCount)
            line -= preambleLineCount;

        return new ScriptDiagnostic(
            diagnostic.Id,
            diagnostic.Severity.ToString(),
            diagnostic.GetMessage(),
            line,
            column,
            path);
    }
}
