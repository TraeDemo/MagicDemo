using System.Diagnostics.CodeAnalysis;
using Magic.Core;
using Magic.Core.TestItem;
using Magic.Views;

#if NETCOREAPP || NETSTANDARD
namespace Magic.Models.TestItems;
#endif

/// <summary>
/// 自定义输入测试项
/// </summary>
public partial class InputItem_Limit : Model
{
	#region 定义
	#region 数据项
	[NotNull] public NumberResult? Val { get; init; }
	#endregion

	#region 设置项
	[NotNull] public ComboSet<float>? Unit { get; init; }

	[NotNull] public FloatSet? Lower { get; init; }
	[NotNull] public FloatSet? Upper { get; init; }
	#endregion
	#endregion

	#region 配置
	public InputItem_Limit()
	{ }

	public InputItem_Limit(int _)
	{
		Val = new() { Visibility = TestMode.Default, Scale = 1, Unit = "Ω" };

		Unit = new() { Visibility = TestMode.Sample, ItemList = new() { new("Ω", 1), new("kΩ", 0.001f) } };
		Lower = new() { Visibility = TestMode.Sample, Value = 0, Min = 0, Max = 99999, Unit = "Ω" };
		Upper = new() { Visibility = TestMode.Sample, Value = 0, Min = 0, Max = 99999, Unit = "Ω" };
	}

	/// <summary>
	/// 更新单位
	/// </summary>
	private void UpdateUnit()
	{
		Val.Unit = Unit.Display;
		Lower.Unit = Unit.Display;
		Upper.Unit = Unit.Display;
	}

	/// <summary>
	/// 单位更改时的委托
	/// </summary>
	private void OnUnitChanged()
	{
		UpdateUnit();
		Val.OnPropertyChanged(nameof(Val.Unit));
		Lower.OnPropertyChanged(nameof(Lower.Unit));
		Upper.OnPropertyChanged(nameof(Upper.Unit));
	}

	protected override void OnSync(int index)
	{
		UpdateUnit();
		Unit.Changed = OnUnitChanged;
		if(GlobalConfig.Mode == TestMode.Normal)
		{
			Val.Label = $"{Lower.Display}~{Upper.Display}{Val.Unit}";
		}
	}
	#endregion

	#region 操作
	public override Helper.Code Polling()
	{
		var (_, txt) = MainThread.InvokeOnMainThreadAsync(() => MessagePopup.DisplayMultiView($"{Helper.Translate("Input")} {Name}({Val.Label})", [Helper.Translate("Accept")], maxLength: 64, keyboard: Keyboard.Numeric)).Result;
		Val.Update(double.TryParse(txt, out var val) ? val : 0);

		Val.IsFail = Val.Value < Lower || Val.Value > Upper;
		Finish(GlobalConfig.Mode);
		return Helper.Code.None;
	}
	#endregion
}
