using System.ComponentModel;
using System.Reflection;
using Magic.Models.Devices;
using Magic.Demo.Scripting;
using static Magic.Core.Helper;

namespace Magic.Core.TestItem;

public enum Grade { Prototype, Template, Item }

/// <summary>
/// Browser-compatible subset of the original test-item model.
/// Scripts can override either the original parameterless Polling() or Polling(int).
/// </summary>
public class Model : INotify
{
    public static Dictionary<Type, Model> Prototype { get; } = [];
    public static List<Model> Templates { get; set; } = [];

    private bool isFinished;
    private bool isFail;

    public int ID { get; set; }
    public string? Name { get; protected set; }
    public string? Key { get; protected set; }
    public string? Note { get; set; }
    public DateTime TimeStamp { get; set; }
    public TestMode Visibility { get; set; } = TestMode.Default;
    public bool IsVisible { get => Visibility.HasFlag(TestMode.Sample); set => Visibility = value ? Visibility | TestMode.Sample : Visibility & ~TestMode.Sample; }
    public bool IsHighlight { get => Visibility.HasFlag(TestMode.Normal); set => Visibility = value ? Visibility | TestMode.Normal : Visibility & ~TestMode.Normal; }
    public bool IsOffset { get => Visibility.HasFlag(TestMode.Offset); set => Visibility = value ? Visibility | TestMode.Offset : Visibility & ~TestMode.Offset; }
    public bool IsReport { get => Visibility.HasFlag(TestMode.Report); set => Visibility = value ? Visibility | TestMode.Report : Visibility & ~TestMode.Report; }
    public bool IsParallel { get; protected set; }
    public bool IsFinished { get => isFinished; protected set => isFinished = value; }
    public bool IsFail { get => isFail; protected set => isFail = value; }
    public virtual bool IsAvailable => true;
    public virtual int PollInterval => 100;
    public virtual int UpdateInterval => 100;

    public List<Parameter> ParameterList { get; } = [];

    public event PropertyChangedEventHandler? PropertyChanged;

    public void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string propertyName = "")
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public void MakePrototype()
    {
        if (ParameterList.Count > 0) return;
        var type = GetType();
        Key = type.Name;
        Name = Helper.Translate(Key);
        TimeStamp = DateTime.Now;
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead) continue;
            if (typeof(Parameter).IsAssignableFrom(property.PropertyType))
            {
                var parameter = property.GetValue(this) as Parameter;
                if (parameter is null && property.CanWrite && Activator.CreateInstance(property.PropertyType) is Parameter created)
                {
                    parameter = created;
                    property.SetValue(this, parameter);
                }

                if (parameter is not null)
                {
                    parameter.Name = property.Name;
                    ParameterList.Add(parameter);
                }
            }
        }
    }

    public void Sync(Grade grade, int index = -1)
    {
        MakePrototype();
        OnSync(index);
        foreach (var result in ParameterList.OfType<Result>())
            result.Label ??= result.Name;
    }

    protected virtual void OnSync(int index) { }

    public void Reset()
    {
        IsFail = false;
        IsFinished = false;
        foreach (var result in ParameterList.OfType<Result>()) result.Reset();
    }

    protected virtual void Finish(TestMode mode)
    {
        Stop();
        IsFinished = true;
        IsFail = ParameterList.OfType<Result>().Any(result => result.Visibility.HasFlag(mode) && result.IsFail == true);
    }

    public virtual Code Stop() => Code.None;
    public virtual Code Download(int index) => Code.None;
    public virtual Code Startup(int index) => Code.None;

    /// <summary>Current upstream signature.</summary>
    public virtual Code Polling(int index) => Polling();

    /// <summary>Signature used by the supplied custom scripts.</summary>
    public virtual Code Polling() => Code.None;

    public Code PollingItem(int index = 0)
    {
        var method = GetType().GetMethod(
            nameof(Polling),
            BindingFlags.Public | BindingFlags.Instance,
            binder: null,
            types: Type.EmptyTypes,
            modifiers: null);

        if (method is not null && method.DeclaringType != typeof(Model))
            return (Code)method.Invoke(this, null)!;

        return Polling(index);
    }
}

/// <summary>Minimal direct-current-resistance base used by EnvTemp_NTC.</summary>
public abstract class DCR : Model
{
    protected M4010 m4010 => Device.Instances.OfType<M4010>().FirstOrDefault() ?? new M4010();

    public NumberResult Res { get; init; } = new() { Scale = 3, Unit = "Ω" };
    public FloatSet Lower { get; init; } = new() { Value = 0, Min = 0, Max = double.MaxValue, Unit = "Ω" };
    public FloatSet Upper { get; init; } = new() { Value = double.MaxValue, Min = 0, Max = double.MaxValue, Unit = "Ω" };

    protected DCR() { }

    protected DCR(int init)
    {
        Res = new() { Visibility = TestMode.Normal | TestMode.Report, Scale = 3, Unit = "Ω" };
        Lower = new() { Visibility = TestMode.Default, Value = 0, Min = 0, Max = 99999, Unit = "Ω" };
        Upper = new() { Visibility = TestMode.Default, Value = 99999, Min = 0, Max = 99999, Unit = "Ω" };
    }

    public override Code Polling()
    {
        var resistance = ScriptRuntime.NextResistance();
        Res.Update(resistance);
        Res.IsFail = Res.Value < Lower.Value || Res.Value > Upper.Value;
        Finish(GlobalConfig.Mode);
        return Code.None;
    }
}
