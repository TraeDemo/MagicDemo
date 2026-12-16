namespace Magic.Models.Common;

public readonly record struct SignalElement(int Address, byte Value)
{
    public bool IsSet(byte[] bytes)
        => Address > 0 && Address < bytes.Length && (bytes[Address] & Value) > 0;

    public void Set(byte[] bytes)
    {
        if (Address > 0 && Address < bytes.Length)
            bytes[Address] |= Value;
    }

    public void Reset(byte[] bytes)
    {
        if (Address > 0 && Address < bytes.Length)
            bytes[Address] &= (byte)~Value;
    }
}

public record struct SignalGroup(SignalElement Running, SignalElement OK, SignalElement NG, SignalElement[] Items);
