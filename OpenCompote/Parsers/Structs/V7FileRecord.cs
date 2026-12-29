namespace OpenCompote.SGA.Parsers.Structs;

internal readonly struct V7FileRecord(
    uint nameOffset,
    uint rawDataOffset,
    uint compressSize,
    uint decompressSize,
    uint modified,
    byte verificationType,
    byte storageType,
    uint crc,
    uint hashOffset
)
{
    public uint NameOffset { get; } = nameOffset;
    public uint RawDataOffset { get; } = rawDataOffset;
    public uint CompressedSize { get; } = compressSize;
    public uint Size { get; } = decompressSize;
    public uint Modified { get; } = modified;
    public byte VerificationType { get; } = verificationType;
    public byte StorageType { get; } = storageType;
    public uint CRC { get; } = crc;
    public uint HashOffset { get; } = hashOffset;

}