using System.ComponentModel;
using System.Runtime.CompilerServices;
using Magic.Demo.Scripting;

namespace Magic.Core;

[Flags]
public enum TestMode
{
    None = 0,
    Normal = 1 << 0,
    Sample = 1 << 1,
    Offset = 1 << 2,
    Debug = 1 << 3,
    Report = 1 << 4,
    Register = 1 << 5,
    Default = Normal | Sample,
}

public enum StateInfo
{
    Init,
    Ready,
    Load,
    Stop,
    Break,
    Running,
    OK,
    NG,
    Finish,
    Warning,
    Error,
    Fault,
}

public enum SignalInput { None, Stop, Start }

public struct SignalStruct
{
    public SignalInput Input { get; set; }
    public int Station { get; set; }
    public object? Arg { get; set; }
}

/// <summary>Original Magic.Core.Helper.Code.</summary>
public static partial class Helper
{
    public enum Code
    {
        None,
        Offline,
        NotFound,
        NotSample,
        StateMismatch,
        Message,
        Stop,
    }

    public const string DISP_READY = "--";

    public static string Translate(string source) => ScriptRuntime.Translate(source);

    public static int PtrToStructure<T>(byte[] rec, int index, out T value) where T : struct
    {
        value = default;
        if (rec is null || index < 0 || index > rec.Length - 4)
            return 4;

        if (typeof(T) == typeof(float))
        {
            value = (T)(object)BitConverter.ToSingle(rec, index);
        }
        else if (typeof(T) == typeof(int))
        {
            value = (T)(object)BitConverter.ToInt32(rec, index);
        }
        else if (typeof(T) == typeof(short))
        {
            value = (T)(object)BitConverter.ToInt16(rec, index);
        }

        return 4;
    }

    public static void FormatFloat(double? value, object? owner, out double? number, out string display)
    {
        var scale = (owner as IFloat)?.Scale ?? 3;
        number = value is null ? null : Math.Round(value.Value, scale);
        display = number is null ? DISP_READY : number.Value.ToString("F" + scale);
    }

    public static void FormatFloat(double value, int scale, out double number, out string display)
    {
        number = Math.Round(value, scale);
        display = number.ToString("F" + scale);
    }

    public static T LimitValue<T>(T value, T min, T max) where T : struct, IComparable<T>
        => value.CompareTo(min) < 0 ? min : value.CompareTo(max) > 0 ? max : value;

    public static void LimitValue<T>(this ref T value, T min, T max) where T : struct, IComparable<T>
    {
        if (value.CompareTo(min) < 0) value = min;
        if (value.CompareTo(max) > 0) value = max;
    }

    public static T? ReadObjectFromString<T>(string buffer, IEnumerable<Type>? knownTypes = null) where T : class
        => System.Text.Json.JsonSerializer.Deserialize<T>(buffer);
}

public sealed class CodeException : Exception
{
    public Helper.Code Code { get; }

    public CodeException(Helper.Code code) : base(code.ToString()) => Code = code;

    public CodeException(string? message) : base(message) => Code = Helper.Code.Message;
}

/// <summary>Minimal device registry; concrete M4xxx devices are in Magic.Models.Devices.</summary>
public abstract class Device
{
    public static List<Device> Instances { get; } = [];

    protected Device() => Instances.Add(this);

    public string Name => GetType().Name;
    public bool? IsChecked { get; set; }

    public static void ResetInstances() => Instances.Clear();

    public static void StateChanged(StateInfo info, int station)
    {
        foreach (var device in Instances.OfType<Magic.Models.Devices.M4xxx>())
            device.ApplyState(info, station);
    }
}

public interface IFloat
{
    int? Scale { get; set; }
    ScaleFormat Format { get; set; }

    public enum ScaleFormat { F, E, G, Unit }
}

public interface IValue { object? GetValue(); }

public interface INotify : INotifyPropertyChanged
{
    void OnPropertyChanged([CallerMemberName] string propertyName = "");
}

public abstract class Parameter : INotify
{
    public int ID { get; internal set; }
    public string? Key { get; internal set; }
    public TestMode Visibility { get; set; }
    public bool IsVisible { get => Visibility.HasFlag(TestMode.Sample); set => Visibility = value ? Visibility | TestMode.Sample : Visibility & ~TestMode.Sample; }
    public bool IsHighlight { get => Visibility.HasFlag(TestMode.Normal); set => Visibility = value ? Visibility | TestMode.Normal : Visibility & ~TestMode.Normal; }
    public bool IsReport { get => Visibility.HasFlag(TestMode.Report); set => Visibility = value ? Visibility | TestMode.Report : Visibility & ~TestMode.Report; }
    public string? Name { get; set; }
    public string? Unit { get; set; }
    public abstract string? Display { get; }
    public Action? Changed { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void OnPropertyChanged([CallerMemberName] string propertyName = "")
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected void OnChanged<T>(ref T store, T value, [CallerMemberName] string propertyName = "")
    {
        if (EqualityComparer<T>.Default.Equals(store, value)) return;
        store = value;
        Changed?.Invoke();
        OnPropertyChanged(propertyName);
    }

    public override string? ToString() => $"{Name}:{Display}{Unit}";
}

public abstract class Result : Parameter
{
    public string? Label { get; set; }
    public bool? IsFail { get; set; }

    public virtual void Reset() => IsFail = null;
}

public abstract class StringResult<T> : Result, IValue where T : struct
{
    protected string? display = Helper.DISP_READY;
    private T value;

    public override string? Display => display;
    public T Value { get => value; protected set => this.value = value; }

    object? IValue.GetValue() => Value;

    public void Update(T value, string? text)
    {
        Value = value;
        display = text;
    }

    public void Update(StringResult<T> value)
    {
        Value = value.Value;
        display = value.display;
    }

    public override void Reset()
    {
        base.Reset();
        display = Helper.DISP_READY;
    }
}

public class NumberResult : StringResult<double>, IFloat
{
    public int? Scale { get; set; }
    public IFloat.ScaleFormat Format { get; set; }

    public void Update(double value)
    {
        Helper.FormatFloat(value, this, out var number, out var display);
        Value = number ?? value;
        this.display = display;
    }

    public void Update(ref double value)
    {
        Update(value);
        value = Value;
    }

    /// <summary>Input-item popup path: parse the typed text and use the button index as NG/OK.</summary>
    public void Update(int selection, string? text)
    {
        Update(double.TryParse(text, out var number) ? number : 0);
        if (!string.IsNullOrWhiteSpace(text)) display = text;
        IsFail = selection == 0;
    }
}

public abstract class Set : Parameter
{
    public bool Readonly { get; set; }
    public abstract void SyncValue(Parameter template);
}

public abstract class Set<T> : Set, IValue where T : struct
{
    protected T? val;

    public override string? Display => val?.ToString();
    public T? Value { get => val; init => val = value; }
    object? IValue.GetValue() => val;

    public void SetValue(T value)
    {
        if (object.Equals(val, value)) return;
        val = value;
        Assert();
    }

    public virtual void Assert()
    {
        Changed?.Invoke();
        OnPropertyChanged(nameof(Value));
    }

    public override void SyncValue(Parameter template)
    {
        if (template is Set<T> other) val = other.val;
    }

    public static implicit operator T?(Set<T>? value) => value?.val;
}

public class NumericSet<T> : Set<T> where T : struct, IComparable<T>
{
    public T Min { get; set; }
    public T Max { get; set; }

    public override void Assert()
    {
        if (val is not null) val = Helper.LimitValue(val.Value, Min, Max);
        base.Assert();
    }
}

public sealed class FloatSet : NumericSet<double>, IFloat
{
    public int? Scale { get; set; }
    public IFloat.ScaleFormat Format { get; set; }

    public override string? Display
    {
        get
        {
            Magic.Core.Helper.FormatFloat(val, this, out _, out var display);
            return display;
        }
    }
}

public sealed class ComboSet<T> : Set
{
    private int index;

    public int Index { get => index; set => OnChanged(ref index, value); }
    public T? Value => index >= 0 && index < ItemList.Count ? ItemList[index].Value : default;
    public List<ComboItem<T>> ItemList { get; set; } = [];
    public override string? Display => index >= 0 && index < ItemList.Count ? ItemList[index].Label : null;

    public ComboSet() { }

    public ComboSet(bool _) => Reset();

    public void Reset()
    {
        ItemList.Clear();
        if (typeof(T).IsEnum)
        {
            foreach (var value in Enum.GetValues(typeof(T)))
                ItemList.Add(new ComboItem<T>(value.ToString(), (T)value));
        }
    }

    public void SetIndex(int value)
    {
        if (value >= 0) Index = value;
    }

    public void SetValue(T value) => Index = ItemList.FindIndex(item => EqualityComparer<T>.Default.Equals(item.Value, value));

    public override void SyncValue(Parameter template)
    {
        if (template is ComboSet<T> other) index = other.index;
    }

    public static implicit operator T?(ComboSet<T>? value) => value is null ? default : value.Value;
}

public class ComboItem<T>
{
    public string? Label { get; set; }
    public T? Value { get; set; }

    public ComboItem() { }

    public ComboItem(string? name, T value)
    {
        Label = name;
        Value = value;
    }
}

public sealed class CommandSet : Set
{
    public System.Windows.Input.ICommand? Command { get; set; }
    public override string? Display => null;
    public override void SyncValue(Parameter template) { }
}
