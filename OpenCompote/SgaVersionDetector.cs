using System.Buffers.Binary;

namespace OpenCompote.SGA;

/// <summary>
/// Version detector is a static class used for Detection if a stream is SGA archive and what version is this archive.
/// </summary>
internal static class SgaVersionDetector
{   
    /// <summary>
    /// Detects if `stream` contains SGA archive and his version.
    /// </summary>
    /// <param name="stream">archive stream</param>
    /// <returns>Found SGA version.</returns>
    /// <exception cref="ArgumentNullException">Stream parameter was null.</exception>
    /// <exception cref="ArgumentException">Stream is not readable or seekable.</exception>
    /// <exception cref="InvalidDataException">Stream is not sga archive or has invalid/unsupported version.</exception>
    public static SgaVersion Detect(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!stream.CanRead || !stream.CanSeek)
            throw new ArgumentException("Stream must be readable and seekable.");

        long originalPosition = stream.Position;

        try
        {
            // Parse and test if current file is SGA archive.
            Span<byte> magicBuffer = stackalloc byte[8];
            stream.ReadExactly(magicBuffer);

            if (!magicBuffer.SequenceEqual("_ARCHIVE"u8))
                throw new InvalidDataException("File is not a valid SGA Archive. (invalid magic byte)");
            

            // Read the sga version from the file
            Span<byte> versionBuffer = stackalloc byte[4];
            stream.ReadExactly(versionBuffer);

            // Test if the version is valid version using little endian encoding.
            uint versionLittleEndian = BinaryPrimitives.ReadUInt32LittleEndian(versionBuffer);
            SgaVersion? version = TryGetVersion(versionLittleEndian);
            if(version != null)
                return (SgaVersion)version;
            
            // Test if the version is valid version using big endian encoding.
            uint versionBigEndian = BinaryPrimitives.ReadUInt32BigEndian(versionBuffer);
            version = TryGetVersion(versionBigEndian);
            if(version != null)
                return (SgaVersion)version;

            throw new InvalidDataException($"SGA version '{versionLittleEndian}' is not supported or is invalid.");
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }

    // Parse the read value into the valid options of SgaVersion enum. 
    private static SgaVersion? TryGetVersion(uint version)
    {
        return version switch
        {
            2 => SgaVersion.V2,
            4 => SgaVersion.V4,
            5 => SgaVersion.V5,
            7 => SgaVersion.V7,
            _ => null
        };
    }
}
