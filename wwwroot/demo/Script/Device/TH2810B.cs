using System.Text;
using static Magic.Core.Helper;
using static Magic.Models.Devices.ILCR;

#if NETCOREAPP || NETSTANDARD
namespace Magic.Models.Devices;
#endif

public class TH2810B : SCPI, ILCR
{
	protected override byte[] ID { get; } = Encoding.ASCII.GetBytes("Tonghui");

	protected override int Baudrate => 9600;

	private bool isInit = false; //标记完成初始化
	private SetStruct setOld = new();
	public Code Set(SetStruct set)
	{
		var code = Code.None;
		if(!isInit)
		{
			isInit = true;
			code = WriteLine("*CLS");
			if(code != Code.None)
				return code;

			Thread.Sleep(20);
			code = WriteLine("FUNC:IMP LSQ");
			if(code != Code.None)
				return code;

			Thread.Sleep(20);
			code = WriteLine("TRIG:SOUR BUS");
			if(code != Code.None)
				return code;

			Thread.Sleep(20);
			code = WriteLine("FUNC:IMP:RANG:AUTO 1");
			if(code != Code.None)
				return code;
		}

		if(set.Volt != setOld.Volt)
		{
			Thread.Sleep(20);
			code = WriteLine($"VOLT {set.Volt switch { VoltEm.Volt_100mV => 0.1, VoltEm.Volt_500mV => 0.3, _ => 1 }}");
			if(code != Code.None)
				return code;
		}

		if(set.Freq != setOld.Freq)
		{
			Thread.Sleep(20);
			code = WriteLine($"FREQ {set.Freq switch { FreqEm.Freq_100Hz => 100, FreqEm.Freq_120Hz => 120, FreqEm.Freq_1kHz => 1000, _ => 10000 }}");
			if(code != Code.None)
				return code;
		}

		if(set.Speed != setOld.Speed || set.Avg != setOld.Avg)
		{
			Thread.Sleep(20);
			code = WriteLine($"APER " + (set.Speed switch { SpeedEm.Speed_Fast => "FAST", SpeedEm.Speed_Mid => "MED", _ => "SLOW" }) + "," + set.Avg);
			if(code != Code.None)
				return code;
		}

		setOld = set;
		return code;
	}

	public Code Get(out DataStruct data)
	{
		data = new DataStruct();
		var code = Transmit("*TRG", out var rec);
		if(code != Code.None)
			return code;

		data.IsFinish = true;
		float.TryParse(rec?.Split(',').FirstOrDefault(), out data.Data.Ls);
		return code;
	}
}
