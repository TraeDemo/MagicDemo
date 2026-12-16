#define SHARE_STATION //此宏标记开关量不区分工位; 各工位信号独立时删除此行
//#define STATION_UNION //工位联测. 即工位切换过程中不重置信号. 注意:联测时,测试中信号只能通过0x20和0x22控制,因为IO卡信号会在切换工位时重置.
using Magic.Core;
using Magic.Models.Common;
namespace Magic.Models.Devices;

/// <summary>
/// 每个测试项输出独立的开关量信号
/// </summary>
public partial class M4010 : M4xxx
{
	/// <summary>
	/// 指定信号输出时测试项状态. true,测试项不合格时输出; 否则合格时输出
	/// </summary>
	const bool IsOutputOnNG = true;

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

#if SHARE_STATION
	/// <summary>
	/// 开关量信号,此处以PLC口为例.
	/// 位:    0   | 1  | 2  | 3  | 4  | 5
	/// 信号:测试中|合格|电阻|匝间|绝缘|耐压
	/// </summary>
	static readonly SignalGroup[] OutputSignal =
	[
		new(new() { Address= 0x22, Value= 0x01 }, //测试中
			new() { Address= 0x22, Value= 0x02 }, //合格
			new() { Address= 0x00, Value= 0x00 }, //--

			//各测试项信号,按模板顺序排列
			//注意:此列表必须与测试项模板定义顺序一致!
			[
				new() { Address= 0x00, Value= 0x00 }, //--
				new() { Address= 0x22, Value= 0x04 }, //电阻
				new() { Address= 0x22, Value= 0x04 }, //三相电阻
				new() { Address= 0x00, Value= 0x00 }, //电感
				new() { Address= 0x00, Value= 0x00 }, //三相电感
				new() { Address= 0x22, Value= 0x04 }, //平衡度
				new() { Address= 0x00, Value= 0x00 }, //反嵌
				new() { Address= 0x22, Value= 0x08 }, //匝间
				new() { Address= 0x22, Value= 0x08 }, //三相匝间
				new() { Address= 0x22, Value= 0x10 }, //绝缘
				new() { Address= 0x22, Value= 0x20 }, //耐压
				new() { Address= 0x00, Value= 0x00 }, //直流耐压
			]),
	];
#else
	/// <summary>
	/// 独立开关量信号,此例中PLC口输出测试状态,7号位DCIO板输出测试项信号.
	/// </summary>
	static readonly SignalGroup[] OutputSignal =
	[
		//工位-1
		new(new() { Address= 0x22, Value= 0x01 }, //测试中
			new() { Address= 0x22, Value= 0x02 }, //合格
			new() { Address= 0x22, Value= 0x04 }, //不合格

			//各测试项信号,按模板顺序排列
			//注意:此列表必须与模板测试项定义顺序一致
			[
				new() { Address= 0x00, Value= 0x00 }, //--
				new() { Address= 0x0A, Value= 0x01 }, //电阻
				new() { Address= 0x0A, Value= 0x10 }, //电感
				new() { Address= 0x0A, Value= 0x01 }, //平衡度
				new() { Address= 0x12, Value= 0x01 }, //反嵌
				new() { Address= 0x12, Value= 0x10 }, //匝间
				new() { Address= 0x12, Value= 0x10 }, //三相匝间
				new() { Address= 0x1A, Value= 0x01 }, //绝缘
				new() { Address= 0x1A, Value= 0x10 }, //耐压
				new() { Address= 0x1A, Value= 0x10 }, //直流耐压
			]),

		//工位-2
		new(new() { Address= 0x22, Value= 0x01 }, //测试中
			new() { Address= 0x22, Value= 0x02 }, //合格
			new() { Address= 0x22, Value= 0x04 }, //不合格
			[
				new() { Address= 0x00, Value= 0x00 }, //--
				new() { Address= 0x0A, Value= 0x02 }, //电阻
				new() { Address= 0x0A, Value= 0x20 }, //电感
				new() { Address= 0x0A, Value= 0x02 }, //平衡度
				new() { Address= 0x12, Value= 0x02 }, //反嵌
				new() { Address= 0x12, Value= 0x20 }, //匝间
				new() { Address= 0x12, Value= 0x20 }, //三相匝间
				new() { Address= 0x1A, Value= 0x02 }, //绝缘
				new() { Address= 0x1A, Value= 0x20 }, //耐压
				new() { Address= 0x1A, Value= 0x20 }, //直流耐压
			]),

		//工位-3
		new(new() { Address= 0x22, Value= 0x01 }, //测试中
			new() { Address= 0x22, Value= 0x02 }, //合格
			new() { Address= 0x22, Value= 0x04 }, //不合格
			[
				new() { Address= 0x00, Value= 0x00 }, //--
				new() { Address= 0x0A, Value= 0x04 }, //电阻
				new() { Address= 0x0A, Value= 0x40 }, //电感
				new() { Address= 0x0A, Value= 0x04 }, //平衡度
				new() { Address= 0x12, Value= 0x04 }, //反嵌
				new() { Address= 0x12, Value= 0x40 }, //匝间
				new() { Address= 0x12, Value= 0x40 }, //三相匝间
				new() { Address= 0x1A, Value= 0x04 }, //绝缘
				new() { Address= 0x1A, Value= 0x40 }, //耐压
				new() { Address= 0x1A, Value= 0x40 }, //直流耐压
			]),

		//工位-4
		new(new() { Address= 0x22, Value= 0x01 }, //测试中
			new() { Address= 0x22, Value= 0x02 }, //合格
			new() { Address= 0x22, Value= 0x04 }, //不合格
			[
				new() { Address= 0x00, Value= 0x00 }, //--
				new() { Address= 0x0A, Value= 0x08 }, //电阻
				new() { Address= 0x0A, Value= 0x80 }, //电感
				new() { Address= 0x0A, Value= 0x08 }, //平衡度
				new() { Address= 0x12, Value= 0x08 }, //反嵌
				new() { Address= 0x12, Value= 0x80 }, //匝间
				new() { Address= 0x12, Value= 0x80 }, //三相匝间
				new() { Address= 0x1A, Value= 0x08 }, //绝缘
				new() { Address= 0x1A, Value= 0x80 }, //耐压
				new() { Address= 0x1A, Value= 0x80 }, //直流耐压
			]),
	];
#endif

	/// <summary>
	/// 每个测试项输出独立的开关量信号
	/// </summary>
	protected override void SetSignal(StateInfo info, int station)
	{
		if(GlobalConfig.Mode == TestMode.Normal)
		{
#if SHARE_STATION
			station = 0;
#else
			if(station < 0 || station >= OutputSignal.Length)
				return;
#endif
			switch(info)
			{
			case StateInfo.Running:
#if STATION_UNION
				if(station == 0)
#endif
				{
					Array.Clear(bytes);
					OutputSignal[station].OK.Set(bytes);
					OutputSignal[station].Running.Set(bytes);
				}
				break;
			case StateInfo.OK:
			case StateInfo.NG:
				foreach(var item in GlobalConfig.Doc!.Items.Where(s => s.IsHighlight).GroupBy(x => x.ID))
				{
					if(item.Key >= 0 && item.Key < OutputSignal[station].Items?.Length)
					{
						if(IsOutputOnNG == item.Any(s => s.IsFail))
						{
							OutputSignal[station].Items[item.Key].Set(bytes);
						}
					}
				}

				if(info == StateInfo.NG)
				{
					OutputSignal[station].NG.Set(bytes);
					OutputSignal[station].OK.Reset(bytes);
				}

#if STATION_UNION
				if(station + 1 == GlobalConfig.Setting.StationNum)
#endif
				{
					OutputSignal[station].Running.Reset(bytes); //测试完成复位测试中信号
				}
				break;
			default:
				break;
			}

			bytes[SIGNAL_LIGHT_ADDR] = (byte)(info switch
			{
				StateInfo.Running => 0x01,
				StateInfo.OK => 0x02,
				StateInfo.NG => 0x0C,
				_ => 0x00
			} << (station == 0 ? 0 : 4));
		}
		else
		{
			Array.Clear(bytes);
		}

		bytes[SIGNAL_PANEL_ADDR] = info switch { StateInfo.Running => 0x09, StateInfo.OK => 0x02, StateInfo.NG => 0x04, _ => 0x00 };
		SetOutput(0, bytes);
	}
}
