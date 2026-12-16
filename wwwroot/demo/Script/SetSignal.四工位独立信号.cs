using Magic.Core;
using Magic.Models.Common;
namespace Magic.Models.Devices;

/// <summary>
/// 四工位独立的指示灯和开关量信号
/// </summary>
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
	static readonly SignalGroup[,] OutputSignal =
	{
		//独立三色灯信号
		{ 
			//工位-1
			new(new() { Address= 0x20, Value= 0x01 }, //测试中
				new() { Address= 0x11, Value= 0x02 }, //合格
				new() { Address= 0x11, Value= 0x0C }, //不合格
				[]),

			//工位-2
			new(new() { Address= 0x20, Value= 0x02 }, //测试中
				new() { Address= 0x11, Value= 0x20 }, //合格
				new() { Address= 0x11, Value= 0xC0 }, //不合格
				[]),

			//工位-3
			new(new() { Address= 0x20, Value= 0x10 }, //测试中
				new() { Address= 0x19, Value= 0x02 }, //合格
				new() { Address= 0x19, Value= 0x0C }, //不合格
				[]),

			//工位-4
			new(new() { Address= 0x20, Value= 0x20 }, //测试中
				new() { Address= 0x19, Value= 0x20 }, //合格
				new() { Address= 0x19, Value= 0xC0 }, //不合格
				[]),
		},

		//独立开关量信号
		{
			//工位-1
			new(new() { Address= 0x22, Value= 0x01 }, //测试中
				new() { Address= 0x09, Value= 0x01 }, //合格
				new() { Address= 0x09, Value= 0x10 }, //不合格
				[]),

			//工位-2
			new(new() { Address= 0x22, Value= 0x02 }, //测试中
				new() { Address= 0x09, Value= 0x02 }, //合格
				new() { Address= 0x09, Value= 0x20 }, //不合格
				[]),

			//工位-3
			new(new() { Address= 0x22, Value= 0x04 }, //测试中
				new() { Address= 0x09, Value= 0x04 }, //合格
				new() { Address= 0x09, Value= 0x40 }, //不合格
				[]),

			//工位-4
			new(new() { Address= 0x22, Value= 0x08 }, //测试中
				new() { Address= 0x09, Value= 0x08 }, //合格
				new() { Address= 0x09, Value= 0x80 }, //不合格
				[]),
		}
	};

	/// <summary>
	/// 开关量信号控制
	/// </summary>
	protected override void SetSignal(StateInfo info, int station)
	{
		if(GlobalConfig.Mode == TestMode.Normal && station >= 0 && station < OutputSignal.GetLength(1))
		{
			for(int i = 0; i < OutputSignal.GetLength(0); i++)
			{
				switch(info)
				{
				case StateInfo.Running:
					Array.Clear(bytes);
					OutputSignal[i, station].Running.Set(bytes);
					break;
				case StateInfo.OK:
					OutputSignal[i, station].OK.Set(bytes);
					OutputSignal[i, station].Running.Reset(bytes);
					break;
				case StateInfo.NG:
					OutputSignal[i, station].NG.Set(bytes);
					OutputSignal[i, station].Running.Reset(bytes);
					break;
				default:
					Array.Clear(bytes);
					break;
				}
			}
		}
		else
		{
			Array.Clear(bytes);
		}

		bytes[SIGNAL_PANEL_ADDR] = info switch { StateInfo.Running => 0x01, StateInfo.OK => 0x02, StateInfo.NG => 0x04, _ => 0x00 };
		SetOutput(0, bytes);
	}
}
