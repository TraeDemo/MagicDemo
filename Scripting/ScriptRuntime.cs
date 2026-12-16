using Magic.Core;
using Magic.Models.Devices;

namespace Magic.Demo.Scripting;

public sealed record ScriptInputRequest(string Title, IReadOnlyList<string?> Buttons, int MaxLength, string? Keyboard, string? InitialValue);

public sealed record ScriptInputResult(int Selection, string? Text)
{
    public static ScriptInputResult Ok(string? text = "0", int selection = 2) => new(selection, text);
    public static ScriptInputResult Ng(string? text = "0") => new(0, text);
}

public sealed record ScriptOutputRecord(DateTimeOffset Time, string Device, int Index, byte[] Bytes)
{
    public string Hex => Convert.ToHexString(Bytes);
}

public sealed record ScriptTransmitRecord(DateTimeOffset Time, string Device, byte[] Sent, int ReceiveLength);

public sealed record ScriptScpiRecord(DateTimeOffset Time, string Command);

public sealed record ScriptSavedFile(DateTimeOffset Time, string FileName, byte[] Content);

public sealed record ScriptDialogRecord(DateTimeOffset Time, string Title, string Message, string Buttons);

public sealed class ScriptExecutionTrace
{
    public List<string> Logs { get; } = [];
    public List<ScriptOutputRecord> Outputs { get; } = [];
    public List<ScriptTransmitRecord> Transmissions { get; } = [];
    public List<ScriptScpiRecord> ScpiCommands { get; } = [];
    public List<ScriptSavedFile> SavedFiles { get; } = [];
    public List<ScriptDialogRecord> Dialogs { get; } = [];
}

/// <summary>
/// Bridges compiled scripts to the browser demo. All members are safe for synchronous WASM execution.
/// </summary>
public static class ScriptRuntime
{
    private static Func<string, string> translator = source => source;

    public static ScriptExecutionTrace Current { get; private set; } = new();
    public static Func<ScriptInputRequest, Task<ScriptInputResult>>? InputHandler { get; set; }
    public static Func<double> ResistanceFactory { get; set; } = () => 1.0;
    public static string ScpiResponse { get; set; } = "+1.000E+03";
    public static Microsoft.Maui.Storage.FileResult? PickedFile { get; set; }

    public static void SetTranslator(Func<string, string>? translator) => ScriptRuntime.translator = translator ?? (source => source);

    public static string Translate(string source) => translator(source);

    public static double NextResistance() => ResistanceFactory();

    public static ScriptExecutionTrace BeginExecution(bool clearDevices = true)
    {
        Current = new ScriptExecutionTrace();
        if (clearDevices) Device.ResetInstances();
        GlobalConfig.Doc ??= new Doc();
        return Current;
    }

    public static void Reset()
    {
        InputHandler = null;
        ResistanceFactory = () => 1.0;
        ScpiResponse = "+1.000E+03";
        PickedFile = null;
        Serilog.Log.Entries.Clear();
        Current = new ScriptExecutionTrace();
        Device.ResetInstances();
        GlobalConfig.ResetForDemo();
    }

    internal static void RecordLog(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {message}";
        Current.Logs.Add(line);
    }

    internal static void RecordOutput(string device, int index, byte[] bytes)
        => Current.Outputs.Add(new ScriptOutputRecord(DateTimeOffset.Now, device, index, bytes));

    internal static void RecordTransmit(string device, byte[] sent, int receiveLength)
        => Current.Transmissions.Add(new ScriptTransmitRecord(DateTimeOffset.Now, device, sent, receiveLength));

    internal static void RecordScpi(string command)
        => Current.ScpiCommands.Add(new ScriptScpiRecord(DateTimeOffset.Now, command));

    internal static void RecordSavedFile(string fileName, byte[] content)
        => Current.SavedFiles.Add(new ScriptSavedFile(DateTimeOffset.Now, fileName, content));

    internal static void RecordDialog(string title, string message, string buttons)
        => Current.Dialogs.Add(new ScriptDialogRecord(DateTimeOffset.Now, title, message, buttons));
}
