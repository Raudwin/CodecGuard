namespace CodecGuard.Core;

// Values cross the helper pipe. Keep the standard assignments stable.
public enum Codec
{
    Unknown = 0, Sbc = 1, Aac = 2,
#if EXPERIMENTAL_CODECS
    AptX = 3, AptXHd = 4, AptXLl = 5, AptXAdaptive = 6, Ldac = 7
#endif
}

public static class CodecCatalog
{
#if EXPERIMENTAL_CODECS
    public static bool Experimental => true;
#else
    public static bool Experimental => false;
#endif

    public static bool Known(this Codec codec) => codec != Codec.Unknown && Enum.IsDefined(codec);

    // Standard ID 0xff is shared by vendor codecs. Missing or unknown pairs stay passive.
    public static Codec Identify(ulong standard, ulong vendor, ulong vendorCodec) => standard switch
    {
        0 => Codec.Sbc,
        2 => Codec.Aac,
#if EXPERIMENTAL_CODECS
        0xff => (vendor, vendorCodec) switch
        {
            (0x004f, 0x0001) => Codec.AptX,
            (0x00d7, 0x0024) => Codec.AptXHd,
            (0x000a or 0x00d7, 0x0002) => Codec.AptXLl,
            (0x00d7, 0x00ad) => Codec.AptXAdaptive,
            (0x012d, 0x00aa) => Codec.Ldac,
            _ => Codec.Unknown
        },
#endif
        _ => Codec.Unknown
    };

    public static string OptionLabel(this Codec codec) => codec == Codec.Unknown ? "Monitor only" : codec.Label();

    // Also used for profiles and privacy-filtered diagnostics. Never emit arbitrary enum values.
    public static string Label(this Codec codec) => codec switch
    {
        Codec.Sbc => "SBC",
        Codec.Aac => "AAC",
#if EXPERIMENTAL_CODECS
        Codec.AptX => "aptX",
        Codec.AptXHd => "aptX HD",
        Codec.AptXLl => "aptX LL",
        Codec.AptXAdaptive => "aptX Adaptive",
        Codec.Ldac => "LDAC",
#endif
        _ => "UNKNOWN"
    };
}
