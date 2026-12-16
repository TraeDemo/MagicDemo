using Magic.Core;
namespace Magic.Models.Devices;

public partial class M4010 : M4xxx
{
	/// <summary>
	/// 三色灯
	/// </summary>
	const int SIGNAL_LIGHT_ADDR = 0x20;

	/// <summary>
	/// 开关量
	/// </summary>
	const int SIGNAL_OUT_ADDR = 0x22;

	/// <summary>
	/// 前面板指示信号
	/// </summary>
	const int SIGNAL_PANEL_ADDR = 0x23;

	/// <summary>
	/// 输出序列
	/// </summary>
	private readonly byte[] bytes = new byte[DATA_SIZE];

	/// <summary>
	/// 输出信号
	/// </summary>
	protected override void SetSignal(StateInfo info, int station)
	{
		if(GlobalConfig.Mode == TestMode.Normal)
		{
			var output = (byte)(info switch
			{
				StateInfo.Running => 0x01,
				StateInfo.OK => 0x0A,
				StateInfo.NG => 0x0C,
				_ => 0x00
			} << (station == 0 ? 0 : 4));

			bytes[SIGNAL_OUT_ADDR] = output;
			bytes[SIGNAL_LIGHT_ADDR] = output;
		}
		else
		{
			Array.Clear(bytes);
		}

		bytes[SIGNAL_PANEL_ADDR] = info switch { StateInfo.Running => 0x09, StateInfo.OK => 0x02, StateInfo.NG => 0x04, _ => 0x00 };
		SetOutput(0, bytes);
		if(info == StateInfo.OK || info == StateInfo.NG)
		{
			Thread.Sleep(TimeSpan.FromSeconds(info == StateInfo.OK ? 0.5 : 5.0)); //蜂鸣时间(s)
			bytes[SIGNAL_OUT_ADDR] &= 0x77; //停止蜂鸣
			bytes[SIGNAL_LIGHT_ADDR] &= 0x77;
			SetOutput(0, bytes);
		}
	}
}
