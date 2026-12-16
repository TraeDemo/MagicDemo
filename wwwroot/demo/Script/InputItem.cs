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
public partial class InputItem : Model
{
	[NotNull] public NumberResult? Val { get; init; }

	public InputItem()
	{ }

	public InputItem(int _)
	{
		Val = new() { Visibility = TestMode.Default, Scale = 1, Unit = "" };
	}

	public override Helper.Code Polling()
	{
		var (Sel, Txt) = MainThread.InvokeOnMainThreadAsync(() => MessagePopup.DisplayMultiView($"{Helper.Translate("Input")}", [Helper.Translate("NG"), null, Helper.Translate("OK")], maxLength: 64, keyboard: Keyboard.Text)).Result;
		Val.Update(Sel, Txt);
		Val.IsFail = Sel == 0;
		Finish(GlobalConfig.Mode);
		return Helper.Code.None;
	}
}
