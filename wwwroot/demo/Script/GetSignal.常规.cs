using Magic.Core;
using static Magic.Core.Helper;
namespace Magic.Models.Devices;

public partial class M4010 : M4xxx
{
	/// <summary>
	/// 无输入时的状态
	/// </summary>
	const byte NONE = 0x00;

	/// <summary>
	/// 启停信号地址
	/// </summary>
	const int SIGNAL_INPUT_ADDR = 0x21;

	/// <summary>
	/// 上次输入. 注意:多路输入定制时,可修改此值数据类型,通过位操作拼接
	/// </summary>
	private byte? lastetInput = null;

	/// <summary>
	/// 输入序列
	/// </summary>
	private byte[]? inputs;

	/// <summary>
	/// 实时温度
	/// </summary>
	public bool IsTemperatureEnable { get; set; } = true;

	/// <summary>
	/// 安全光幕
	/// </summary>
	public bool IsLightCurtainEnable { get; set; } = false;

	/// <summary>
	/// 当前输入状态.高电平有效
	/// </summary>
	/// <param name="addr">地址</param>
	/// <returns>值</returns>
	public byte GetInput(int addr)
	{
		addr += COMM_OFFSET;
		return addr < inputs?.Length ? (byte)~inputs[addr] : byte.MinValue;
	}

	/// <summary>
	/// 查询输入信号
	/// </summary>
	/// <param name="signal">信号处理</param>
	/// 位:    0   |     1   |   2  |    3    |      4    |     5     |   6  |  7
	/// 信号:按键-1|按键-停止|按键-2|按键-停止|前面板-启动|前面板-停止|光幕-1|光幕-2
	protected override bool GetSignal(ref SignalStruct signal)
	{
		var code = Transmit([(byte)CMD.CMD_GET_INPUT, 0x00, DATA_SIZE], out inputs, DATA_SIZE + COMM_OFFSET);
		if(code != Code.None || inputs is null)
			return true;

		if(IsTemperatureEnable)
		{
			PtrToStructure(inputs, TEMPERATURE_ADDR + COMM_OFFSET, out float temp);
			GlobalConfig.UpdateTemperature(temp);
		}

		var input = GetInput(SIGNAL_INPUT_ADDR);
		if(!IsLightCurtainEnable)
		{
			input &= 0x3F; //屏蔽安全光幕
		}

		if(lastetInput is not null && input != lastetInput)
		{
			var lastet = lastetInput.Value; //上次状态
			if((input & 0xEA) != NONE) //任何停止按下置停止标志
			{
				signal.Input = SignalInput.Stop;
			}
			else
			{
				switch(GlobalConfig.Setting.StartMode)
				{
				case StartMode.Panel:
					if((input & 0x10) == NONE && (lastet & 0x10) != NONE) //前面板启动时,忽略其它启动信号输入
					{
						signal.Input = SignalInput.Start;
					}
					break;
				case StartMode.Button:
					if(input == NONE)
					{
						signal.Station = lastet switch { 0x01 => 0, 0x04 => 1, _ => -1 };
						signal.Input = signal.Station >= 0 ? SignalInput.Start : SignalInput.None;
					}
					break;
				case StartMode.Cover:
					if(lastet == NONE)
					{
						signal.Station = input switch { 0x01 => 0, 0x04 => 1, _ => -1 };
						signal.Input = signal.Station >= 0 ? SignalInput.Start : SignalInput.None;
					}
					else if(input == NONE)
					{
						signal.Input = SignalInput.Stop;
					}
					break;
				default:
					break;
				}
			}
		}

		lastetInput = input;
		return true;
	}
}
