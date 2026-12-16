using Magic.Demo.Devices;

namespace Magic.Demo.Core;

public static class DisplayExtensions
{
    public static string UnitLabel(this TestStepSnapshot step) => step.TestType switch
    {
        DeviceTestKind.IR => "MΩ",
        DeviceTestKind.GB or DeviceTestKind.DGB => "mΩ",
        DeviceTestKind.LC or DeviceTestKind.PW => "mA",
        _ => "kV"
    };

    public static string ResultText(this TestStepSnapshot? step) => step is null ? "—" : step.IsCompleted ? step.IsPassed ? "OK" : "NG" : step.IsActive ? "测试中" : "等待";
}
