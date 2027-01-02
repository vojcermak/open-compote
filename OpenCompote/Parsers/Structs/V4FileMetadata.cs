namespace OpenCompote.SGA.Parsers.Structs;

internal readonly struct V4FileMetadata(
    string FileName,
    uint crc
)
{
    public string FileName { get; } = FileName;
    public uint CRC {get;} = crc;
}
