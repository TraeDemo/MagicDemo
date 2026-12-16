using Magic.Core;
using Magic.Core.TestItem;

namespace Magic;

[Flags]
public enum StartMode
{
    None = 0,
    Panel = 1 << 0,
    Button = 1 << 1,
    PLC = 1 << 2,
    Cover = 1 << 3,
    Barcode = 1 << 8,
    Interface = 1 << 9,
    Remote = 1 << 10,
    Hardware = Panel | Button | PLC,
    Software = Barcode | Interface | Remote,
}

public sealed class Setting
{
    public int StationNum { get; set; } = 2;
    public StartMode StartMode { get; set; } = StartMode.Panel;
}

public interface ICrossPlatform
{
    void Sync();
}

public sealed class DemoCrossPlatform : ICrossPlatform
{
    public int SyncCount { get; private set; }
    public void Sync() => SyncCount++;
}

/// <summary>Global configuration used by scripts; safe to mutate from demo pages.</summary>
public static class GlobalConfig
{
    public const float AbsoluteZero = -273.15f;

    public static Setting Setting { get; set; } = new();
    public static TestMode Mode { get; set; } = TestMode.Normal;
    public static float Temperature { get; set; } = 25f;
    public static int Station { get; set; }
    public static Doc? Doc { get; set; }
    public static ICrossPlatform? CrossPlatform { get; set; } = new DemoCrossPlatform();

    public static void UpdateTemperature(float value) => Temperature = value;

    public static void ResetForDemo()
    {
        Setting = new Setting();
        Mode = TestMode.Normal;
        Temperature = 25f;
        Station = 0;
        Doc = null;
    }
}

/// <summary>Minimal current document used by signal scripts.</summary>
public sealed class Doc
{
    public List<Model> Items { get; set; } = [];
}
