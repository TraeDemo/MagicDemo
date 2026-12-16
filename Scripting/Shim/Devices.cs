using Magic.Core;
using Magic.Demo.Scripting;
using Code = Magic.Core.Helper.Code;

namespace Magic.Models.Devices;

public enum CMD : byte
{
    CMD_GET_INPUT = 0x01,
}

/// <summary>Simulated M4 device base used by compiled signal scripts.</summary>
public abstract class M4xxx : Magic.Core.Device
{
    protected const int DATA_SIZE = 64;
    protected const int COMM_OFFSET = 4;
    protected const int TEMPERATURE_ADDR = 0x30;

    private readonly List<byte[]> outputWrites = [];
    private SignalStruct lastSignal;

    public IReadOnlyList<byte[]> OutputWrites => outputWrites;
    public byte[]? LastOutput => outputWrites.Count == 0 ? null : outputWrites[^1];
    public StateInfo LastState { get; private set; } = StateInfo.Ready;
    public int LastStation { get; private set; }

    public event Action<int, byte[]>? Output;

    protected virtual void SetSignal(StateInfo info, int station) { }

    protected virtual bool GetSignal(ref SignalStruct signal) => false;

    public void ApplyState(StateInfo info, int station)
    {
        LastState = info;
        LastStation = station;
        SetSignal(info, station);
    }

    public bool PollSignal(ref SignalStruct signal)
    {
        var result = GetSignal(ref signal);
        lastSignal = signal;
        return result;
    }

    public SignalStruct ReadSignal()
    {
        var signal = lastSignal;
        PollSignal(ref signal);
        return signal;
    }

    public void SetOutput(int index, byte[] bytes)
    {
        var copy = (byte[])bytes.Clone();
        outputWrites.Add(copy);
        ScriptRuntime.RecordOutput(GetType().FullName ?? GetType().Name, index, copy);
        Output?.Invoke(index, copy);
    }

    public Code Transmit(byte[] sent, out byte[]? received, int bytes)
    {
        ScriptRuntime.RecordTransmit(GetType().Name, sent, bytes);
        received = CreateInputFrame(bytes);
        return Code.None;
    }

    private static byte[] CreateInputFrame(int bytes)
    {
        var frame = new byte[Math.Max(bytes, COMM_OFFSET + 4)];
        Array.Fill(frame, (byte)0xFF); // active-low inputs: no button pressed
        var temperature = BitConverter.GetBytes(GlobalConfig.Temperature);
        var offset = TEMPERATURE_ADDR + COMM_OFFSET;
        if (offset >= 0 && offset + 4 <= frame.Length)
            temperature.CopyTo(frame, offset);
        return frame;
    }

    public void ResetTemperature()
    {
        GlobalConfig.UpdateTemperature(25f);
        ScriptRuntime.RecordLog("M4010 temperature reset");
    }
}

/// <summary>Concrete fallback used by scripts that only consume M4010.</summary>
public partial class M4010 : M4xxx
{
    public bool IsTemperatureEnable { get; set; } = true;
    public bool IsLightCurtainEnable { get; set; }
}

public abstract class SCPI
{
    protected abstract byte[] ID { get; }
    protected virtual int Baudrate => 9600;

    public Code WriteLine(string line)
    {
        ScriptRuntime.RecordScpi(line);
        return Code.None;
    }

    public Code Transmit(string command, out string? response)
    {
        ScriptRuntime.RecordScpi(command);
        response = ScriptRuntime.ScpiResponse;
        return Code.None;
    }
}

public interface ILCR
{
    Code Set(SetStruct set);
    Code Get(out DataStruct data);

    public struct SetStruct
    {
        public VoltEm Volt;
        public FreqEm Freq;
        public SpeedEm Speed;
        public int Avg;
    }

    public struct DataStruct
    {
        public bool IsFinish;
        public Measurement Data;
    }

    public struct Measurement
    {
        public float Ls;
        public float Lp;
        public float Rs;
        public float Q;
    }

    public enum VoltEm { Volt_100mV, Volt_500mV, Volt_1V }
    public enum FreqEm { Freq_100Hz, Freq_120Hz, Freq_1kHz, Freq_10kHz }
    public enum SpeedEm { Speed_Fast, Speed_Mid, Speed_Slow }
}
