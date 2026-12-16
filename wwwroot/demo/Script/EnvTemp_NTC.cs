using System.Diagnostics.CodeAnalysis;
using System.Text;
using CommunityToolkit.Maui.Storage;
using Magic.Core;
using Magic.Core.TestItem;

#if NETCOREAPP || NETSTANDARD
namespace Magic.Models.TestItems;
#endif

/// <summary>
/// 客户自行导入热敏表,并通过测量热敏电阻反推温度,代替系统温度,可对绕组阻值进行温度折算
/// </summary>
public partial class EnvTemp_NTC : DCR
{
	[NotNull] public NumberResult? Temp { get; init; }
	[NotNull] public List<R_T>? R_T_Table { get; init; }
	[NotNull] public CommandSet? ImportData_Command { get; init; }
	[NotNull] public CommandSet? ExportData_Command { get; init; }

	private static readonly PickOptions pickOptions = new()
	{
		FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
		{
			{ DevicePlatform.WinUI, [".csv"]},
			{ DevicePlatform.Android,  ["*/*"] },
		})
	};

	#region 配置
	public EnvTemp_NTC()
	{ }

	/// <summary>
	/// 构建测试项原型
	/// </summary>
	public EnvTemp_NTC(int init) : base(init)
	{
		R_T_Table = new();
		Temp = new() { Scale = 1, Unit = "℃" };
		ImportData_Command = new() { Visibility = TestMode.Sample };
		ExportData_Command = new() { Visibility = TestMode.Sample };

		Res.Visibility = TestMode.None;
		Lower.Visibility = TestMode.None;
		Upper.Visibility = TestMode.None;
		Temp.Visibility = TestMode.Default;
	}

	protected override void OnSync(int index)
	{
		base.OnSync(index);
		ImportData_Command.Command ??= new Command(() => MainThread.BeginInvokeOnMainThread(async () =>
		{
			var result = await FilePicker.PickAsync(pickOptions);
			if(result is not null)
			{
				R_T_Table.Clear();
				using var stream = await result.OpenReadAsync();
				using var reader = new StreamReader(stream);
				while(reader.ReadLine() is string str && str.Split(',') is string[] spl && spl.Length >= 2)
				{
					if(float.TryParse(spl[0], out var t) && double.TryParse(spl[1], out var s))
					{
						R_T_Table.Add(new(t, s));
					}
				}

				await Shell.Current.DisplayAlertAsync(Helper.Translate("Tip"), Helper.Translate($"Import {R_T_Table.Count} Complete"), Helper.Translate("Accept"));
			}
		}));

		ExportData_Command.Command ??= new Command(() => MainThread.BeginInvokeOnMainThread(async () =>
		{
			StringBuilder builder = new($"T,R{Environment.NewLine}");
			if(R_T_Table?.Count > 0)
			{
				R_T_Table.ForEach(s =>
				{
					builder.Append(s.Temp);
					builder.Append(',');
					builder.Append(s.Std);
					builder.AppendLine();
				});
			}
			else
			{
				builder.AppendLine("-55,1155.23\r\n0,31.673\r\n55,2.906\r\n250,0.028");
			}

			using var stream = new MemoryStream(Encoding.UTF8.GetBytes(builder.ToString()));
			var fileSaverResult = await FileSaver.Default.SaveAsync("R_T.csv", stream, CancellationToken.None);
			if(fileSaverResult.IsSuccessful)
			{
				GlobalConfig.CrossPlatform?.Sync();
				await Shell.Current.DisplayAlertAsync(Helper.Translate("Tip"), Helper.Translate("Export Complete"), Helper.Translate("Accept"));
			}
		}));
	}
	#endregion

	public override Helper.Code Polling()
	{
		var code = base.Polling();
		if(IsFinished)
		{
			var item = R_T_Table.FirstOrDefault(s => s.Std < Res.Value);
			if(item is not null)
			{
				m4010.IsTemperatureEnable = false;
				GlobalConfig.Temperature = item.Temp;
			}

			Temp.Update(GlobalConfig.Temperature);
		}

		return code;
	}
}

public record class R_T(float Temp, double Std);
