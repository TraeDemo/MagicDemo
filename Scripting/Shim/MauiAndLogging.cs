using Magic.Demo.Scripting;

namespace Microsoft.Maui
{
    public class Keyboard
    {
        public static Keyboard Default { get; } = new();
        public static Keyboard Text { get; } = new();
        public static Keyboard Numeric { get; } = new();
        public static Keyboard Chat { get; } = new();
        public static Keyboard Email { get; } = new();
        public static Keyboard Telephone { get; } = new();
        public static Keyboard Url { get; } = new();
    }
}

namespace Microsoft.Maui.ApplicationModel
{
    public static class MainThread
    {
        public static bool IsMainThread => true;

        public static void BeginInvokeOnMainThread(Action action) => action();

        public static Task InvokeOnMainThreadAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }

        public static Task<T> InvokeOnMainThreadAsync<T>(Func<T> function)
            => Task.FromResult(function());

        public static Task InvokeOnMainThreadAsync(Func<Task> function) => function();

        public static Task<T> InvokeOnMainThreadAsync<T>(Func<Task<T>> function) => function();
    }
}

namespace Microsoft.Maui.Controls
{
    public class Command : System.Windows.Input.ICommand
    {
        private readonly Action<object?> execute;
        private readonly Func<object?, bool>? canExecute;

        public Command(Action execute)
        {
            ArgumentNullException.ThrowIfNull(execute);
            this.execute = _ => execute();
        }

        public Command(Action<object> execute)
        {
            ArgumentNullException.ThrowIfNull(execute);
            this.execute = value => execute(value!);
        }

        public Command(Action execute, Func<bool> canExecute)
        {
            this.execute = _ => execute();
            this.canExecute = _ => canExecute();
        }

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;

        public void Execute(object? parameter) => execute(parameter);

        public void ChangeCanExecute() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    public sealed class Shell
    {
        public static Shell Current { get; } = new();

        public Task DisplayAlertAsync(string title, string message, string cancel)
        {
            ScriptRuntime.RecordDialog(title, message, cancel);
            return Task.CompletedTask;
        }

        public Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel)
        {
            ScriptRuntime.RecordDialog(title, message, accept + "/" + cancel);
            return Task.FromResult(true);
        }

        public Task<string> DisplayActionSheetAsync(string title, string? cancel, string? destruction, params string[] buttons)
            => Task.FromResult(buttons.FirstOrDefault() ?? cancel ?? string.Empty);

        public Task<string> DisplayPromptAsync(
            string title,
            string? message,
            string accept = "OK",
            string cancel = "Cancel",
            string? placeholder = null,
            int maxLength = -1,
            Keyboard? keyboard = null,
            string initialValue = "")
            => Task.FromResult(initialValue);
    }
}

namespace Microsoft.Maui.Devices
{
    public sealed class DevicePlatform
    {
        public static DevicePlatform WinUI { get; } = new();
        public static DevicePlatform Android { get; } = new();
        public static DevicePlatform iOS { get; } = new();
        public static DevicePlatform Browser { get; } = new();
    }
}

namespace Microsoft.Maui.Storage
{
    using Microsoft.Maui.Devices;

    public sealed class FilePickerFileType
    {
        public FilePickerFileType(IDictionary<DevicePlatform, IEnumerable<string>> fileTypes) { }
    }

    public sealed class PickOptions
    {
        public string? PickerTitle { get; set; }
        public FilePickerFileType? FileTypes { get; set; }
    }

    public sealed class FileResult
    {
        public string FullPath { get; init; } = string.Empty;
        public string FileName { get; init; } = string.Empty;
        public Func<CancellationToken, Task<Stream>>? OpenReadAsyncFunc { get; init; }

        public Task<Stream> OpenReadAsync()
            => OpenReadAsyncFunc?.Invoke(CancellationToken.None) ?? Task.FromResult<Stream>(new MemoryStream());
    }

    public static class FilePicker
    {
        public static Task<FileResult?> PickAsync(PickOptions? options = null)
            => Task.FromResult(ScriptRuntime.PickedFile);
    }
}

namespace CommunityToolkit.Maui.Storage
{
    public sealed class FileSaverResult
    {
        public bool IsSuccessful { get; init; } = true;
        public string? FilePath { get; init; }
        public Exception? Exception { get; init; }
    }

    public interface IFileSaver
    {
        Task<FileSaverResult> SaveAsync(string fileName, Stream stream, CancellationToken cancellationToken = default);
    }

    public sealed class FileSaver : IFileSaver
    {
        public static FileSaver Default { get; } = new();

        public async Task<FileSaverResult> SaveAsync(string fileName, Stream stream, CancellationToken cancellationToken = default)
        {
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, cancellationToken);
            ScriptRuntime.RecordSavedFile(fileName, memory.ToArray());
            return new FileSaverResult { IsSuccessful = true, FilePath = fileName };
        }
    }
}

namespace Serilog
{
    public static class Log
    {
        public static List<string> Entries { get; } = [];

        public static void Debug(string message) => Write("DBG", message);
        public static void Debug(string template, params object?[] args) => Write("DBG", Format(template, args));
        public static void Information(string message) => Write("INF", message);
        public static void Information(string template, params object?[] args) => Write("INF", Format(template, args));
        public static void Warning(string message) => Write("WRN", message);
        public static void Warning(string template, params object?[] args) => Write("WRN", Format(template, args));
        public static void Error(string message) => Write("ERR", message);
        public static void Error(string template, params object?[] args) => Write("ERR", Format(template, args));
        public static void Error(Exception exception, string message) => Write("ERR", message + " " + exception);
        public static void Verbose(string message) => Write("VRB", message);
        public static void Verbose(string template, params object?[] args) => Write("VRB", Format(template, args));

        private static string Format(string template, object?[] args)
        {
            try { return args.Length == 0 ? template : string.Format(template, args); }
            catch (FormatException) { return template + " " + string.Join(", ", args); }
        }

        private static void Write(string level, string message)
        {
            var line = $"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}";
            Entries.Add(line);
            ScriptRuntime.RecordLog(line);
        }
    }
}

namespace Magic.Views
{
    using Microsoft.Maui;

    public static class MessagePopup
    {
        public static async Task<(int Selection, string? Text)> DisplayMultiView(
            string title,
            string? message,
            string[] buttons,
            bool inputBox = false,
            string? placeholder = null,
            int maxLength = -1,
            Keyboard? keyboard = null,
            string initialValue = "",
            bool blankDismiss = true)
        {
            var request = new ScriptInputRequest(title, buttons, maxLength, keyboard?.GetType().Name, initialValue);
            ScriptRuntime.RecordDialog(title, message ?? string.Empty, string.Join(" | ", buttons.Select(x => x ?? "<null>")));
            var result = ScriptRuntime.InputHandler is null
                ? ScriptInputResult.Ok("0")
                : await ScriptRuntime.InputHandler(request);
            return (result.Selection, result.Text);
        }

        // Convenience overload for callers that use the shortened form.
        public static Task<(int Selection, string? Text)> DisplayMultiView(
            string title,
            string[] buttons,
            int maxLength = -1,
            Keyboard? keyboard = null)
            => DisplayMultiView(title, null, buttons, false, null, maxLength, keyboard);

        public static Task DisplayAlertAsync(string title, string? message, string cancel)
        {
            ScriptRuntime.RecordDialog(title, message ?? string.Empty, cancel);
            return Task.CompletedTask;
        }

        public static Task<bool> DisplayAlertAsync(string title, string? message, string accept, string cancel)
        {
            ScriptRuntime.RecordDialog(title, message ?? string.Empty, accept + "/" + cancel);
            return Task.FromResult(true);
        }

        public static Task<string?> DisplayPromptAsync(
            string title,
            string? message,
            string accept = "OK",
            string cancel = "Cancel",
            string? placeholder = null,
            int maxLength = -1,
            Keyboard? keyboard = null,
            string initialValue = "")
        {
            ScriptRuntime.RecordDialog(title, message ?? string.Empty, "prompt");
            return Task.FromResult<string?>(initialValue);
        }
    }
}
