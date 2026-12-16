using Magic.Core;
using Magic.Remote.Core;
namespace Magic.ViewModels;

/// <summary>
/// 远程控制. 通信方式更改后重启生效
/// </summary>
public class RemoteService : IService
{
	/// <summary>
	/// 远程模块列表
	/// </summary>
	private static IRemote[] RemoteModule { get; } = [new NoneHandle(), new Remote.Modbus.Uart(), new Remote.Modbus.Tcp(), new Remote.SCPI.Uart()];

	/// <summary>
	/// 模块名称
	/// </summary>
	public static IntegerPair[] ModulePairs => RemoteModule.Select(s => new IntegerPair() { Label = s.Label, Value = Array.IndexOf(RemoteModule, s) }).ToArray();

	/// <summary>
	/// 当前远程模块
	/// </summary>
	public static IRemote? RemoteHandle => RemoteModule.ElementAtOrDefault(GlobalConfig.Setting.RemoteCtrlPara.Index);

	#region IService
	int IService.Station { get => RemoteFunc(model => model.Station); set => RemoteInvoke(model => model.Station = value); }

	string? IService.Barcode { get => GlobalConfig.Scheduler.State.Stage == Stage.Running ? RemoteFunc(model => model.ProductCode) : GlobalConfig.Doc?.Code; set => RemoteInvoke(model => model.ProductCode = value); }
	Doc? IService.Doc { get => GlobalConfig.Doc; set => GlobalConfig.Doc = value; }
	TestMode IService.TestMode { get => GlobalConfig.Mode; set => GlobalConfig.Mode = value; }
	StateInfo IService.StateInfo => GlobalConfig.Scheduler.State.Info;
	float IService.Temperature => GlobalConfig.Temperature;
	RemotePara IService.RemotePara => GlobalConfig.Setting.RemoteCtrlPara;

	private int idOld = -1;
	string? IService.GetDocName(int id)
	{
		if(id < 0)
			return null;

		if(id == idOld)
			return GlobalConfig.Setting?.LatestDocName;

		if(GlobalConfig.DocInfo is null)
		{
			GlobalConfig.UpdateGlobalDocInfo();
		}

		var doc = GlobalConfig.DocInfo?.Files?.FirstOrDefault(s => s.ID == id);
		if(doc is null)
			return null;

		idOld = id;
		return doc.Name;
	}

	bool IService.CanStart() => GlobalConfig.Scheduler.State.Stage == Stage.Ready && GlobalConfig.Mode > TestMode.None;

	void IService.Stop() => MainThread.BeginInvokeOnMainThread(GlobalConfig.Scheduler.Stop);

	private bool RemoteInvoke(Action<IRemoteViewModel> action)
	{
		if(Shell.Current?.CurrentPage?.BindingContext is not IRemoteViewModel model)
			return false;

		MainThread.BeginInvokeOnMainThread(() => action?.Invoke(model));
		return true;
	}

	private T? RemoteFunc<T>(Func<IRemoteViewModel, T> func) => func is null || Shell.Current.CurrentPage.BindingContext is not IRemoteViewModel model ? default : func(model);

	bool IService.Load(string name) => RemoteInvoke(async model => await model.RemoteLoad(name));

	bool IService.Start() => GlobalConfig.Setting.StartMode == StartMode.Remote && RemoteInvoke(model => model.RemoteStart());

	bool IService.Start(string name) => RemoteInvoke(async model =>
	{
		await model.RemoteLoad(name);
		if(GlobalConfig.Setting.StartMode == StartMode.Remote)
		{
			await model.RemoteStart();
		}
	});

	bool IService.StartItem()
	{
		GlobalConfig.Setting.LatestDocName = null;
		return RemoteInvoke(async model =>
		{
			await model.RemoteUpdateDoc();
			if(GlobalConfig.Setting.StartMode == StartMode.Remote)
			{
				await model.RemoteStart(false);
			}
		});
	}

	void IService.ShowLog(string txt) => RemoteInvoke(model => model.ShowLog(txt));

	void IService.SaveDocFile(string name) => GlobalConfig.SaveDocFile(name);

	bool IService.ReloadDoc(string name) => RemoteInvoke(async model =>
	{
		GlobalConfig.SaveDocFile(name);
		GlobalConfig.Setting.LatestDocName = null;
		await model.RemoteLoad(name);
	});
	#endregion

	public static void ActivelyUpload() => RemoteHandle?.ActivelyUpload();
}
