using System.Collections;
using System.Reflection;
using Magic.Core;
using Magic.Core.TestItem;
using Magic.Models.Devices;

namespace Magic.Demo.Scripting;

public sealed class ScriptItemResult
{
    public string TypeName { get; init; } = string.Empty;
    public string? Name { get; init; }
    public bool IsFinished { get; init; }
    public bool IsFail { get; init; }
    public string Code { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, object?> Values { get; init; } = new Dictionary<string, object?>();
    public IReadOnlyList<ParameterSnapshot> Parameters { get; init; } = [];
    public object? Item { get; init; }
}

public sealed record ParameterSnapshot(string Name, string? Display, string? Unit, bool? IsFail, TestMode Visibility);

public sealed class ScriptRunResult
{
    public ScriptCompileResult Compilation { get; init; } = new();
    public string? SelectedTypeName { get; init; }
    public ScriptItemResult? Item { get; init; }
    public object? Device { get; init; }
    public object? Result { get; init; }
    public Exception? Exception { get; init; }
    public ScriptExecutionTrace Trace { get; init; } = new();
    public bool Success => Compilation.Success && Exception is null;

    public string ToReport()
    {
        var lines = new List<string>();
        if (!Compilation.Success) lines.Add(Compilation.ToDiagnosticText());
        if (Exception is not null) lines.Add(Exception.ToString());
        if (Item is not null)
        {
            lines.Add($"{Item.TypeName}: finished={Item.IsFinished}, fail={Item.IsFail}, code={Item.Code}");
            lines.AddRange(Item.Parameters.Select(p => $"  {p.Name} = {p.Display} {p.Unit} fail={p.IsFail}"));
        }
        lines.AddRange(Trace.Logs);
        lines.AddRange(Trace.Outputs.Select(o => $"OUT {o.Device}[{o.Index}] {o.Hex}"));
        lines.AddRange(Trace.ScpiCommands.Select(c => $"SCPI {c.Command}"));
        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>
/// Reflects over the byte-loaded compiled assembly. Assemblies loaded this way cannot be unloaded;
/// repeated edits should therefore use distinct generated assembly names. No Assembly.Location is used.
/// </summary>
public sealed class ScriptRunner
{
    private const BindingFlags InstanceFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    public async Task<ScriptRunResult> CompileAndRunItemAsync(
        ScriptCompiler compiler,
        string source,
        string? typeName = null,
        bool autoOkInput = true,
        IEnumerable<Microsoft.CodeAnalysis.MetadataReference>? references = null,
        CancellationToken cancellationToken = default)
    {
        var trace = ScriptRuntime.BeginExecution();
        ScriptRuntime.InputHandler = autoOkInput
            ? _ => Task.FromResult(ScriptInputResult.Ok("0"))
            : null;
        var compilation = await compiler.CompileAsync(source, references: references, cancellationToken: cancellationToken);
        if (!compilation.Success || compilation.Assembly is null)
            return new ScriptRunResult { Compilation = compilation, Trace = trace };

        try
        {
            var type = SelectType(compilation.Assembly, typeName, typeof(Model));
            if (type is null)
                throw new InvalidOperationException("No concrete Magic.Core.TestItem.Model derived type was found.");

            EnsureDefaultDevice();
            var item = CreateItem(type) ?? throw new InvalidOperationException($"Cannot create {type.FullName}.");
            if (item is Model model)
            {
                model.MakePrototype();
                model.Sync(Grade.Item);
                model.Reset();
                GlobalConfig.Doc = new Doc { Items = [model] };
            }

            var code = InvokePolling(item);
            return new ScriptRunResult
            {
                Compilation = compilation,
                SelectedTypeName = type.FullName,
                Item = SnapshotItem(item, code),
                Result = item,
                Trace = trace,
            };
        }
        catch (Exception ex)
        {
            return new ScriptRunResult { Compilation = compilation, Exception = Unwrap(ex), Trace = trace };
        }
    }

    public async Task<ScriptRunResult> CompileAndRunDeviceAsync(
        ScriptCompiler compiler,
        string source,
        string? typeName = null,
        IEnumerable<Microsoft.CodeAnalysis.MetadataReference>? references = null,
        StateInfo? state = StateInfo.OK,
        int station = 0,
        CancellationToken cancellationToken = default)
    {
        var trace = ScriptRuntime.BeginExecution();
        var compilation = await compiler.CompileAsync(source, assemblyName: "Magic.DeviceScript", references: references, cancellationToken: cancellationToken);
        if (!compilation.Success || compilation.Assembly is null)
            return new ScriptRunResult { Compilation = compilation, Trace = trace };

        try
        {
            var type = SelectType(compilation.Assembly, typeName, typeof(Magic.Core.Device));
            if (type is null)
                throw new InvalidOperationException("No concrete Magic.Core.Device derived type was found.");

            var device = Activator.CreateInstance(type, nonPublic: true);
            if (device is null) throw new InvalidOperationException($"Cannot create {type.FullName}.");

            if (device is M4xxx m4)
            {
                if (state is { } info) m4.ApplyState(info, station);
                return new ScriptRunResult
                {
                    Compilation = compilation,
                    SelectedTypeName = type.FullName,
                    Device = device,
                    Result = device,
                    Trace = trace,
                };
            }

            return new ScriptRunResult
            {
                Compilation = compilation,
                SelectedTypeName = type.FullName,
                Device = device,
                Result = device,
                Trace = trace,
            };
        }
        catch (Exception ex)
        {
            return new ScriptRunResult { Compilation = compilation, Exception = Unwrap(ex), Trace = trace };
        }
    }

    public async Task<ScriptRunResult> CompileAndRunLcrAsync(
        ScriptCompiler compiler,
        string source,
        string? typeName = null,
        IEnumerable<Microsoft.CodeAnalysis.MetadataReference>? references = null,
        CancellationToken cancellationToken = default)
    {
        var trace = ScriptRuntime.BeginExecution();
        var compilation = await compiler.CompileAsync(source, assemblyName: "Magic.LcrScript", references: references, cancellationToken: cancellationToken);
        if (!compilation.Success || compilation.Assembly is null)
            return new ScriptRunResult { Compilation = compilation, Trace = trace };

        try
        {
            var type = SelectType(compilation.Assembly, typeName, typeof(SCPI));
            if (type is null) throw new InvalidOperationException("No concrete SCPI/ILCR type was found.");
            var device = Activator.CreateInstance(type, nonPublic: true);
            var setType = type.GetMethod("Set")?.GetParameters()[0].ParameterType
                ?? throw new MissingMethodException(type.Name, "Set");
            var set = Activator.CreateInstance(setType)!;
            var setMethod = type.GetMethod("Set", [setType]) ?? throw new MissingMethodException(type.Name, "Set");
            var setCode = setMethod.Invoke(device, [set]);
            var getData = type.GetMethod("Get")!;
            var args = new object?[] { null };
            var getCode = getData.Invoke(device, args);
            return new ScriptRunResult
            {
                Compilation = compilation,
                SelectedTypeName = type.FullName,
                Device = device,
                Result = new { SetCode = setCode, GetCode = getCode, Data = args[0] },
                Trace = trace,
            };
        }
        catch (Exception ex)
        {
            return new ScriptRunResult { Compilation = compilation, Exception = Unwrap(ex), Trace = trace };
        }
    }

    /// <summary>Invokes protected/private SetSignal on an already constructed device.</summary>
    public static object? InvokeSetSignal(Magic.Core.Device device, StateInfo info, int station = 0)
    {
        if (device is M4xxx m4)
        {
            m4.ApplyState(info, station);
            return null;
        }

        var method = FindMethod(device.GetType(), "SetSignal", [typeof(StateInfo), typeof(int)]);
        return method.Invoke(device, [info, station]);
    }

    public static SignalStruct InvokeGetSignal(Magic.Core.Device device, SignalStruct signal = default)
    {
        if (device is M4xxx m4) return m4.ReadSignal();
        var method = FindMethod(device.GetType(), "GetSignal", [typeof(SignalStruct).MakeByRefType()]);
        var args = new object?[] { signal };
        var result = method.Invoke(device, args);
        if (result is not null && result is not true)
            throw new InvalidOperationException($"GetSignal returned {result}.");
        return (SignalStruct)args[0]!;
    }

    public static object? CreateItem(Type type)
    {
        var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        // The original ScriptViewModel loads with CSScript LoadCode<Model>(..., 0), i.e. the int
        // constructor is the prototype/initialization constructor and initializes all parameters.
        var initialization = constructors.FirstOrDefault(c => c.GetParameters() is [{ ParameterType: var p }] && p == typeof(int));
        if (initialization is not null) return initialization.Invoke([0]);
        var parameterless = constructors.FirstOrDefault(c => c.GetParameters().Length == 0);
        if (parameterless is not null) return parameterless.Invoke(null);
        throw new InvalidOperationException($"{type.FullName} has no parameterless or int constructor.");
    }

    public static Type? SelectType(Assembly assembly, string? typeName, Type? baseType = null)
    {
        var types = assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false });
        if (baseType is not null) types = types.Where(baseType.IsAssignableFrom);
        if (!string.IsNullOrWhiteSpace(typeName))
        {
            return types.FirstOrDefault(type => type.FullName == typeName || type.Name == typeName)
                ?? throw new InvalidOperationException($"Type '{typeName}' was not found. Candidates: {string.Join(", ", types.Select(t => t.FullName))}");
        }

        // Prefer the user-declared type over generated/embedded types and the most derived one.
        return types.OrderByDescending(type => GetInheritanceDepth(type)).FirstOrDefault();
    }

    public static string InvokePolling(object item)
    {
        var type = item.GetType();
        var parameterless = type.GetMethod("Polling", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
        object? code;
        if (parameterless is not null && parameterless.DeclaringType != typeof(Model))
        {
            code = parameterless.Invoke(item, null);
        }
        else
        {
            var withIndex = FindMethod(type, "Polling", [typeof(int)]);
            code = withIndex.Invoke(item, [0]);
        }
        return code?.ToString() ?? "None";
    }

    private static ScriptItemResult SnapshotItem(object item, string code)
    {
        var type = item.GetType();
        var model = item as Model;
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        var parameters = new List<ParameterSnapshot>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || !property.CanRead) continue;
            object? value;
            try { value = property.GetValue(item); }
            catch { continue; }
            if (value is Parameter parameter)
            {
                var isFail = value is Result result ? result.IsFail : null;
                parameters.Add(new ParameterSnapshot(property.Name, parameter.Display, parameter.Unit, isFail, parameter.Visibility));
                values[property.Name] = parameter.Display;
            }
            else if (property.Name is "Name" or "IsFinished" or "IsFail" or "Temperature" or "Value")
            {
                values[property.Name] = value;
            }
        }

        if (model is not null)
        {
            foreach (var parameter in model.ParameterList)
            {
                if (parameters.Any(p => p.Name == parameter.Name)) continue;
                parameters.Add(new ParameterSnapshot(parameter.Name ?? parameter.Key ?? "?", parameter.Display, parameter.Unit, (parameter as Result)?.IsFail, parameter.Visibility));
            }
        }

        return new ScriptItemResult
        {
            TypeName = type.FullName ?? type.Name,
            Name = model?.Name ?? type.Name,
            IsFinished = model?.IsFinished ?? ReadBool(item, "IsFinished"),
            IsFail = model?.IsFail ?? ReadBool(item, "IsFail"),
            Code = code,
            Values = values,
            Parameters = parameters,
            Item = item,
        };
    }

    private static bool ReadBool(object item, string property)
        => item.GetType().GetProperty(property)?.GetValue(item) as bool? ?? false;

    private static MethodInfo FindMethod(Type type, string name, Type[] parameters)
        => type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, parameters, null)
            ?? throw new MissingMethodException(type.FullName, name);

    private static int GetInheritanceDepth(Type type)
    {
        var depth = 0;
        while (type.BaseType is not null)
        {
            depth++;
            type = type.BaseType;
        }
        return depth;
    }

    private static void EnsureDefaultDevice()
    {
        if (!Device.Instances.OfType<M4010>().Any())
        {
            try { _ = new M4010(); }
            catch { /* a script may provide its own device */ }
        }
    }

    private static Exception Unwrap(Exception exception)
        => exception is TargetInvocationException { InnerException: not null } target ? target.InnerException! : exception;
}
