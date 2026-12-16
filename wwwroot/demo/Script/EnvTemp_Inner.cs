using System.Diagnostics.CodeAnalysis;
using Magic.Core;
using Magic.Core.TestItem;
using Magic.Models.Devices;
using static Magic.Core.Helper;

#if NETCOREAPP || NETSTANDARD
namespace Magic.Models.TestItems;
#endif

/// <summary>
/// 通过内部温度传感器获取环境温度
/// </summary>
public partial class EnvTemp_Inner : Model
{
	#region 定义
	[NotNull] public NumberResult? Temp { get; init; }

	protected readonly M4010 m4010 = Device.Instances.OfType<M4010>().First();
	#endregion

	#region 配置
	public EnvTemp_Inner()
	{ }

	/// <summary>
	/// 构建测试项原型
	/// </summary>
	public EnvTemp_Inner(int _)
	{
		Temp = new() { Visibility = TestMode.Default, Scale = 1, Unit = "℃" };
	}
	#endregion

	#region 操作
	public override Code Polling()
	{
		m4010.ResetTemperature();
		Temp.Update(GlobalConfig.Temperature);
		Finish(GlobalConfig.Mode);
		return Code.None;
	}
	#endregion
}
