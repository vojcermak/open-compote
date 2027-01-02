namespace OpenCompote.SGA;

/// <summary>
/// Specifies allowed validation options for files stored in SGA archives.
/// </summary>
/// <remarks>
/// Verification is only used on <see cref="SgaVersion.V7"/> and newer. 
/// Older SGA versions does not support custom per file validation.
/// </remarks>
public enum VerificationType
{
    /// <summary>
    /// File does not have any validation active.
    /// </summary>
    None,
    /// <summary>
    /// File is validated using one CRC-32 value.
    /// </summary>
    Crc,
    /// <summary>
    /// File is divided into blocks which are validated using CRC-32 hash.
    /// </summary>
    CrcBlocks,
    /// <summary>
    /// File is divided into blocks which are validated using MD5 hash.
    /// </summary>
    Md5Blocks,
    /// <summary>
    /// File is divided into blocks which are validated using SHA1 hash.
    /// </summary>
    Sha1Blocks,
}
