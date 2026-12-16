using System.Diagnostics.CodeAnalysis;
using Magic;
using Magic.Core;
using Magic.Core.TestItem;
using Magic.Models.Common;
using Magic.Models.Devices;
using Magic.Views;
using Microsoft.Maui.ApplicationModel;
using Serilog;

namespace Magic.Demo.Scripting;

/// <summary>
/// Roslyn loads user assemblies dynamically, so the trimmer cannot infer which shim members their
/// IL/reflection will touch. These field-level dependencies keep the small compatibility surface.
/// </summary>
public static class ScriptShimPreservation
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(TestMode))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(StateInfo))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SignalInput))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SignalStruct))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Grade))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Helper))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(CodeException))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Device))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Parameter))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Result))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberResult))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Set))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(FloatSet))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ComboSet<>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ComboItem<>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(CommandSet))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Model))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(DCR))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(GlobalConfig))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Setting))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Doc))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(StartMode))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SignalElement))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SignalGroup))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(M4xxx))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(M4010))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SCPI))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ILCR))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ILCR.SetStruct))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ILCR.DataStruct))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ILCR.Measurement))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ILCR.VoltEm))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ILCR.FreqEm))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ILCR.SpeedEm))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(MainThread))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Microsoft.Maui.Controls.Shell))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Microsoft.Maui.Controls.Command))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Microsoft.Maui.Keyboard))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Microsoft.Maui.Storage.FilePicker))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Microsoft.Maui.Storage.FileResult))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Microsoft.Maui.Storage.PickOptions))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(CommunityToolkit.Maui.Storage.FileSaver))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Log))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(MessagePopup))]
    public static readonly object?[] PreservedTypes = [];
}
