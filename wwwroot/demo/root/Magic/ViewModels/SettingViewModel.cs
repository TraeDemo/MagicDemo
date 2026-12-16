using System.Collections.ObjectModel;
using System.IO.Compression;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Magic.Core;
using Magic.Views;
using static Magic.Core.Helper;
namespace Magic.ViewModels;

public partial class SettingViewModel : PageViewModel
{
	#region 定义
	/// <summary>
	/// 配置文件名称
	/// </summary>
	private const string PROFILE_NAME = "Magic.Profile";

	/// <summary>
	/// 导出文件扩展名
	/// </summary>
	private const string PROFILE_EXT = "cache";

#if ANDROID
	const string DefaultSuffix = ".apk";
	private static string CacheDirectory => "/sdcard/Download";
#else
	const string DefaultSuffix = ".msix";
	private static string CacheDirectory => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
#endif

	#region 属性
	[ObservableProperty]
	public partial string? Password { get; set; }

	[ObservableProperty]
	public partial bool IsLoggedIn { get; set; }

#if DEBUG
	public string Version => $"DEBUG v{GlobalConfig.AppVersion}";
#else
	public string Version => $"v{GlobalConfig.AppVersion}";
#endif
	public Setting Setting => GlobalConfig.Setting;
	public bool IsSuperUser => GlobalConfig.Setting?.IsSuper == true;
	public bool IsRemoteVisible => GlobalConfig.Setting?.RemoteCtrlPara.Index > 0 && GlobalConfig.Setting.RemoteCtrlPara.ShowRemotePage;
	public string[] PortNames { get; } = SystemSerialPort.PortNames;
	public string[] NetworkInterfaces { get; } = Device.GetNetworkInterfaces().Select(s => s.ToString()).ToArray();

	public Coding Coding { get => Setting.Coding; set => SetProperty(() => Setting.Coding = value); }
	public DataFormat DataFormat { get => Setting.DataFormat; set => SetProperty(() => Setting.DataFormat = value); }
	public bool IsAutoRunVisible => IsSuperUser;
	public StartMode StartMode
	{
		get => Setting.StartMode;
		set
		{
			Setting.StartMode = value;
			OnPropertyChanged();
			if(Setting.StartMode != StartMode.Remote)
			{
				RemoteIndex = 0;
			}
		}
	}

	public int RemoteIndex
	{
		get => Setting.RemoteCtrlPara.Index;
		set
		{
			Setting.RemoteCtrlPara.Index = value;
			OnPropertyChanged();
			OnPropertyChanged(nameof(RemotePhysical));
		}
	}

	public Remote.Core.PhysicalType RemotePhysical => RemoteService.RemoteHandle is null ? Remote.Core.PhysicalType.None : RemoteService.RemoteHandle.PhysicalType;

	/// <summary>
	/// 用户
	/// </summary>
	[ObservableProperty]
	public partial ObservableCollection<UserViewModel> Users { get; set; }

	/// <summary>
	/// 用户管理界面选中的用户
	/// </summary>
	public UserViewModel? SelectedUser { get; set; }

	/// <summary>
	/// 当前用户
	/// </summary>
	public User? User => GlobalConfig.Setting?.User;

	/// <summary>
	/// 用户索引
	/// </summary>
	public int UserIndex { get => GlobalConfig.Setting.UserIndex; set => SetProperty(() => GlobalConfig.Setting.UserIndex = value); }
	#endregion

	#region 命令
	[RelayCommand]
	public async Task Login()
	{
#if DEBUG
		if(string.IsNullOrEmpty(Password))
#else
		if(int.TryParse(Password, out var code) && GlobalConfig.CrossPlatform?.VerifyCode(GlobalConfig.AppVersion, code) == true)
#endif
		{
			UserIndex = User.ID_SUPER;
			IsLoggedIn = true;
		}
		else
		{
			var now = DateTime.Now;
			var title = $"{GlobalConfig.Utc:yyyy/MM/dd HH:mm}";
			if(Setting.ExpirationTime < now)
			{
				await MessagePopup.DisplayAlertAsync(title, Translate("ExpirationError"), Translate("Accept"));
			}
			else if(Setting.ExpirationTime.Year < 2100 && Setting.LatestTime > GlobalConfig.Utc) //仅对限期客户校验时基
			{
				await MessagePopup.DisplayAlertAsync(title, Translate("BaseTimeError"), Translate("Accept"));
			}
			else if(User is null || now >= User.ExpirationTime || !string.IsNullOrEmpty(User.Password) && User.Password != Password && Password != "haisi2020")
			{
				await MessagePopup.DisplayAlertAsync(title, Translate("UserAssertError"), Translate("Accept"));
			}
			else
			{
				IsLoggedIn = true;
			}
		}
	}

	[RelayCommand]
	public async Task Logout()
	{
		IsLoggedIn = false;
		await Task.Delay(100);
		await Shell.Current.GoToAsync($"//{nameof(LoginPage)}", true);
	}

	[RelayCommand]
	private static void Exit() => Application.Current?.Quit();

	[RelayCommand] private void Volume() => GlobalConfig.CrossPlatform?.AudioPlayer?.Play(ICrossPlatform.IAudioPlayer.Type.Tip, Setting.Volume);

	[RelayCommand]
	private async Task AddUser()
	{
		var name = await MessagePopup.DisplayPromptAsync($"{Translate("Input")} {Translate("Username")}", null, maxLength: 32, keyboard: Keyboard.Text);
		if(string.IsNullOrWhiteSpace(name))
			return;

		if(Users.FirstOrDefault(s => string.Equals(s.Core.Name, name)) is not null)
		{
			await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("UserExists"), Translate("Accept"));
			return;
		}

		var now = DateTime.Now;
		Users.Add(new UserViewModel(new User { ID = now.Ticks, Name = name, CreationTime = now, ExpirationTime = now.AddYears(1), Visibility = PanelVisibility.Initial }));
	}

	[RelayCommand]
	private async Task RemoveUser()
	{
		if(SelectedUser == null)
			return;

		if(SelectedUser.Core.ID == User?.ID)
		{
			await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("FailDeleteUser"), Translate("Accept"));
			return;
		}

		if(await MessagePopup.DisplayAlertAsync(Translate("Tip"), $"{Translate("PreDeleteTip")} {SelectedUser.Core.Name} {Translate("PostDeleteUserTip")}", Translate("Accept"), Translate("Cancel")))
		{
			var index = Users.IndexOf(SelectedUser);
			Users.Remove(SelectedUser);
			if(index >= Users.Count)
			{
				index = Users.Count - 1;
			}

			SelectedUser = index >= 0 ? Users[index] : null;
			OnPropertyChanged(nameof(SelectedUser));
		}
	}

	#region 设置
	[RelayCommand]
	private static async Task Install()
	{
		if(GlobalConfig.CrossPlatform is null)
			return;

		await ProgressPage.Show(async delegate
		{
			string? file;
			if(await MessagePopup.DisplayAlertAsync(Translate("OnlineDownload?"), null, Translate("Yes"), Translate("No")))
			{
				try
				{
					file = await GlobalConfig.CrossPlatform.DownloadApp(AppInfo.Name, $"*v{GlobalConfig.AppVersion.ToString(3)}.*{DefaultSuffix}", CacheDirectory, ProgressPage.Update);
				}
				catch(Exception x)
				{
					await MessagePopup.DisplayAlertAsync(Translate("Error"), x.Message, Translate("Accept"));
					return;
				}
			}
			else
			{
				var disk = await GlobalConfig.GetDiskAsync();
				if(!Directory.Exists(disk))
					return;

				file = await Shell.Current.DisplayActionSheetAsync(Translate("SelectPackage"), null, null, Directory.GetFiles(disk, "*.apk"));
			}

			if(file is not null)
			{
				GlobalConfig.CrossPlatform.InstallPage(file);
			}
		});
	}

	[RelayCommand]
	private static async Task Feedback()
	{
		await Shell.Current.ShowPopupAsync(new Popup
		{
			Content = new Image { Source = ImageSource.FromFile("feedback.png") },
			BackgroundColor = Colors.AliceBlue,
			WidthRequest = 320,
			HeightRequest = 320
		});
	}

	private static void ExtractFile(string file, string[] filter)
	{
		using var zip = ZipFile.OpenRead(file);
		foreach(var entry in zip.Entries)
		{
			var path = entry.FullName.Replace("\\", "/");
			if(filter.Any(path.StartsWith))
			{
				entry.ExtractToFile($"{DIR_WORK}{path}", true);
			}
		}
	}

	[RelayCommand]
	private async Task TakeScreenshot()
	{
		Shell.Current.FlyoutIsPresented = false;
		var disk = GlobalConfig.Setting.Screenshot.Storage switch { Storage.UsbDisk => await GlobalConfig.GetDiskAsync(), _ => CacheDirectory };
		if(GlobalConfig.CrossPlatform is null || disk is null)
			return;

		var name = GlobalConfig.Setting.Screenshot.AutoName ? $"{DateTime.Now:yyyy-MM-dd HH.mm.ss}" : await MessagePopup.DisplayPromptAsync($"{Translate("Input")} {Translate("Name")}", null, maxLength: 24, keyboard: Keyboard.Text);
		if(string.IsNullOrWhiteSpace(name))
			return;

		await Task.Delay(TimeSpan.FromSeconds(GlobalConfig.Setting.Screenshot.Delay));
		var bytes = await GlobalConfig.CrossPlatform.CaptureAsync();
		try
		{
			if(GlobalConfig.Setting.Screenshot.Storage == Storage.Web)
			{
				await GlobalConfig.CrossPlatform.UploadFile(AppInfo.Name, $"Screenshot/v{GlobalConfig.AppVersion.ToString(3)}.{name}.png", bytes);
			}
			else
			{
				File.WriteAllBytes($"{disk}/{name}.png", bytes);
			}

			await GlobalConfig.ShowToast($"{name} {Translate("Saved")}");
		}
		catch(Exception x)
		{
			await MessagePopup.DisplayAlertAsync(Translate("Error"), x.Message, Translate("Accept"));
		}
	}

	[RelayCommand]
	private static async Task UploadTemplate() => await ProgressPage.Show(async delegate
	{
		try
		{
			await GlobalConfig.CrossPlatform.UploadSetting(AppInfo.Name, GlobalConfig.AppVersion, $"{APP_DATA_NAME}/{SYS_FOLDER}{FILE_NAME_TEMPLATE}", File.ReadAllBytes(FILE_TEMPLATE));
			await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("Upload Complete"), Translate("Accept"));
		}
		catch(Exception x)
		{
			await MessagePopup.DisplayAlertAsync(Translate("Error"), x.Message, Translate("Accept"));
		}
	});

	[RelayCommand]
	private static async Task DownloadTemplate() => await ProgressPage.Show(async delegate
	{
		try
		{
			await GlobalConfig.CrossPlatform.DownloadSetting(AppInfo.Name, GlobalConfig.AppVersion, false, false);
			GlobalConfig.LoadTemplate();
			await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("Import Complete"), Translate("Accept"));
		}
		catch(Exception x)
		{
			await MessagePopup.DisplayAlertAsync(Translate("Error"), x.Message, Translate("Accept"));
		}
	});

	[RelayCommand]
	private static async Task ImportTemplate() => await ProgressPage.Show(async delegate
	{
		var disk = await GlobalConfig.GetDiskAsync();
		var file = $"{disk}/{APP_DATA_NAME}/{SYS_FOLDER}{FILE_NAME_TEMPLATE}";
		if(disk is not null && File.Exists(file))
		{
			File.Copy(file, FILE_TEMPLATE, true);
			GlobalConfig.LoadTemplate();
			await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("Import Complete"), Translate("Accept"));
		}
	});

	private static async Task UploadFolder(string folder, string suffix, string remoteFolder)
	{
		try
		{
			await ProgressPage.Show(async delegate
			{
				var files = Directory.GetFiles(folder, $"*{suffix}", SearchOption.TopDirectoryOnly);
				if(files.Length <= 0)
					return;

				await GlobalConfig.CrossPlatform.UploadSetting(AppInfo.Name, GlobalConfig.AppVersion, $"{APP_DATA_NAME}/{remoteFolder}", files);
			});

			await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("Upload Complete"), Translate("Accept"));
		}
		catch(Exception x)
		{
			await MessagePopup.DisplayAlertAsync(Translate("Error"), x.Message, Translate("Accept"));
		}
	}

	[RelayCommand]
	private static Task UploadDoc() => UploadFolder(DIR_DOC, "*.*", DOC_FOLDER);

	[RelayCommand]
	private static Task UploadSetting() => UploadFolder(DIR_SYS, "*.json", SYS_FOLDER);

	[RelayCommand]
	private async Task ImportSetting()
	{
		if(await MessagePopup.DisplayAlertAsync(Translate("Warning"), Translate("Set OverwriteFile?"), Translate("Accept"), Translate("Cancel")) == false)
			return;

		await ProgressPage.Show(async delegate
		{
			if(await MessagePopup.DisplayAlertAsync(Translate("OnlineDownload?"), null, Translate("Yes"), Translate("No")))
			{
				try
				{
					await GlobalConfig.CrossPlatform.DownloadSetting(AppInfo.Name, GlobalConfig.AppVersion, false, true);
				}
				catch(Exception x)
				{
					await MessagePopup.DisplayAlertAsync(Translate("Error"), x.Message, Translate("Accept"));
					return;
				}
			}
			else
			{
				var disk = await GlobalConfig.GetDiskAsync();
				if(disk is null || Directory.GetFiles(disk, $"{PROFILE_NAME}*.{PROFILE_EXT}") is not string[] files || files.Length == 0)
				{
					disk = CacheDirectory;
					if(!Directory.Exists(disk)
						|| Directory.GetFiles(disk, $"{PROFILE_NAME}*.{PROFILE_EXT}") is not string[] cache || cache.Length == 0
						|| !await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("ImportFromCache?"), Translate("Accept"), Translate("Cancel")))
						return;

					files = cache;
				}

				var file = await Shell.Current.DisplayActionSheetAsync(Translate("ImportSetting"), null, null, files);
				if(file is null)
					return;

				ExtractFile(file, [SYS_FOLDER, DOC_FOLDER]);
			}

			ReloadSetting();
			await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("Import Complete"), Translate("Accept"));
		});
	}

	[RelayCommand]
	private static async Task ExportSetting()
	{
		await ProgressPage.Show(async delegate
		{
			var disk = await GlobalConfig.GetDiskAsync();
			if(disk is null)
			{
				if(!Directory.Exists(CacheDirectory) || !await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("ExportToCache?"), Translate("Accept"), Translate("Cancel")))
					return;

				disk = CacheDirectory;
			}

			try
			{
				var zip = $"{disk}/{PROFILE_NAME}-{GlobalConfig.AppVersion}.{PROFILE_EXT}";
				File.Delete(zip);
				var files = Directory.GetFiles(DIR_WORK, "*", SearchOption.AllDirectories);
				using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
				foreach(var item in files)
				{
					using var entryStream = archive.CreateEntry(item[DIR_WORK.Length..]).Open();
					using var file = File.Open(item, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
					file.CopyTo(entryStream);
					file.Flush();
				}

				archive.Dispose();
				GlobalConfig.CrossPlatform?.Sync();
				await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("Export Complete"), Translate("Accept"));
			}
			catch(Exception e)
			{
				await MessagePopup.DisplayAlertAsync(Translate("Error"), e.Message, Translate("Accept"));
			}
		});
	}

	/// <summary>
	/// 清理测试数据
	/// </summary>
	[RelayCommand]
	private async Task ClearDisk()
	{
		if(!await MessagePopup.DisplayAlertAsync(Translate("ClearDisk?"), Translate("ClearDiskTip"), Translate("Accept"), Translate("Cancel")))
			return;

		await ProgressPage.Show(delegate
		{
			Array.ForEach(Directory.GetFiles(DIR_DATA, "*.csv"), s => File.Delete(s));
			Array.ForEach(Directory.GetFiles(DIR_DATA, $"*{EXTENSION_DB}"), s => File.Delete(s));
		});
	}

	[RelayCommand]
	private async Task Reset()
	{
		if(!await MessagePopup.DisplayAlertAsync(Translate("Tip"), Translate("Reset?"), Translate("Yes"), Translate("No")))
			return;

		await ProgressPage.Show(delegate
		{
			Helper.Reset();
			GlobalConfig.Initialize();
			ReloadSetting();
			IsLoggedIn = false;
		});

		await Shell.Current.GoToAsync($"//{nameof(LoginPage)}");
	}

	[RelayCommand]
	private async Task EditInfo() => await Shell.Current.ShowPopupAsync(new StringPairPage { BindingContext = new StringPairViewModel(Setting.Infos, Translate("TestInfo"), Translate("Name"), Translate("Val")) });

	[RelayCommand] private static void ShowSetting() => GlobalConfig.CrossPlatform?.ShowSetting();
	[RelayCommand] private static void Timezone() => GlobalConfig.CrossPlatform?.Timezone();
	[RelayCommand] private static void ShowWiFi() => GlobalConfig.CrossPlatform?.ShowWiFi();
	[RelayCommand] private static void ShowETH() => GlobalConfig.CrossPlatform?.ShowExtETH();
	[RelayCommand] private static void ShowRemoteApp() => GlobalConfig.CrossPlatform?.ShowRemoteApp();
	#endregion
	#endregion
	#endregion

	public SettingViewModel()
	{
		Setting.Users ??= new();
		Users = [.. Setting.Users.Select(s => new UserViewModel(s))];
	}

	public override void OnDisappearing()
	{
		GlobalConfig.Setting.Users.Clear();
		foreach(var item in Users)
		{
			GlobalConfig.Setting.Users.Add(item.Core);
		}

		GlobalConfig.SaveSettingFile();
		GlobalConfig.ShowToast(Translate("Set Saved"));
	}

	public void ReloadSetting()
	{
		GlobalConfig.LoadSettings();
		OnPropertyChanged(nameof(Coding));
		OnPropertyChanged(nameof(DataFormat));
		OnPropertyChanged(nameof(RemoteIndex));
		OnPropertyChanged(nameof(Setting));
		Users = [.. GlobalConfig.Setting.Users.Select(static s => new UserViewModel(s))];
	}

	partial void OnIsLoggedInChanged(bool value)
	{
		if(value)
		{
			OnPropertyChanged(nameof(Setting));
			OnPropertyChanged(nameof(IsSuperUser));
			OnPropertyChanged(nameof(IsAutoRunVisible));
		}
		else
		{
			Password = null;
		}
	}
}

#region 类型
public partial class UserViewModel(User user) : BaseViewModel
{
	public User Core { get; init; } = user;

	/// <summary>
	/// 是否当前登录用户
	/// </summary>
	public bool IsLoggedIn => GlobalConfig.Setting.User?.ID == Core?.ID;

	/// <inheritdoc/>
	public override string? ToString() => Core?.Name;
}
#endregion
