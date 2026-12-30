using System.Buffers.Binary;

namespace CodecGuard.Core;

// One fixed-size, versioned event record. No strings, file names or commands.
public static class TraceProtocol
{
    public const int Length = 24;
    public static ReadOnlySpan<byte> Ready => CodecCatalog.Experimental ? "CGX1"u8 : "CG01"u8;

    public static byte[] Encode(Negotiation sample)
    {
        var bytes = new byte[Length];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, sample.Device);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), (int)sample.Codec);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), sample.SampleRate);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(16), sample.At.UtcTicks);
        return bytes;
    }

    public static Negotiation Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length) throw new InvalidDataException("Incorrect event length.");
        ulong device = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        var codec = (Codec)BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]);
        int rate = BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
        long ticks = BinaryPrimitives.ReadInt64LittleEndian(bytes[16..]);
        if (device is 0 or > 0xFFFFFFFFFFFF || !Enum.IsDefined(codec) ||
            rate is <= 0 or > 768000 || ticks < 0 || ticks > DateTimeOffset.MaxValue.UtcTicks)
            throw new InvalidDataException("Invalid codec event.");
        return new(device, codec, rate, new DateTimeOffset(ticks, TimeSpan.Zero).ToLocalTime());
    }
}
