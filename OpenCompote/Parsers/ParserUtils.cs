using System.Buffers.Binary;
using System.Security.Cryptography;

namespace OpenCompote.SGA.Parsers;

internal static class ParserUtils
{
    public static string ReadDynamicString(Span<byte> stringBuffer)
    {
        if(stringBuffer.IsEmpty)
            throw new InvalidDataException("String buffer is empty");

        int stringSize = 0;
        while (stringBuffer[stringSize] != 0)
        {
            stringSize ++;
            if(stringBuffer.Length <= stringSize)
                throw new InvalidDataException("TOC name read after toc.");   
        }

        return System.Text.Encoding.ASCII.GetString(stringBuffer[..stringSize]);
    }

    public static void WriteDynamicString(Stream sgaFile, string inputString)
    {
        byte[] bytes = new byte[inputString.Length + 1];
        System.Text.Encoding.UTF8.GetBytes(inputString, bytes);
        sgaFile.Write(bytes);
    }

    public static byte[] HashMD5(Stream fileStream, long dataLength, ReadOnlySpan<byte> initialValue)
    {
        long originalPosition = fileStream.Position;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        hash.AppendData(initialValue);

        byte[] buffer = GC.AllocateUninitializedArray<byte>(32 * 1024);

        long remaining = dataLength;

        while (remaining > 0)
        {
            int readSize = (int)Math.Min(buffer.Length, remaining);
            int bytesRead = fileStream.Read(buffer, 0, readSize);
            hash.AppendData(buffer.AsSpan(0, bytesRead));
            remaining -= bytesRead;
        }

        fileStream.Position = originalPosition;

        return hash.GetHashAndReset();
    }

    public static byte[] ReadHashList(Span<byte> hashBlock, VerificationType verificationType, uint hashOffset, uint compressedSize, uint blockSize)
    {
        // If verification type is not block or is invalid return an empty array
        if(!Enum.IsDefined(verificationType) ||
           verificationType == VerificationType.None||
           verificationType == VerificationType.Crc)
           return [];

        // Calculate the number of blocks
        uint blockCount = compressedSize / blockSize + (compressedSize % blockSize == 0 ? 0u : 1u);

        int hashSize = verificationType switch
        {
            VerificationType.CrcBlocks => 4, // The size of CRC-32 in bytes
            VerificationType.Md5Blocks => 16, // The size of Md5 digest in bytes
            VerificationType.Sha1Blocks => 20, // The size of Sha1 digest in bytes
            _ => throw new InvalidDataException()
        };

        return hashBlock.Slice((int)hashOffset, (int)(hashSize * blockCount)).ToArray();
    }

    public static uint ConvertToSgaTimestamp(DateTimeOffset? value)
    {
        if (value is null)
            return 0;

        long seconds = value.Value.ToUnixTimeSeconds();

        if (seconds < 0 || seconds > uint.MaxValue)
            throw new InvalidDataException(
                $"Modification time '{value}' cannot be represented in SGA (UInt32 Unix timestamp).");

        return (uint)seconds;
    }

    // This function should be used for reading StorageType in all sga version except
    // for version 2 where the storage type is encoded differently
    public static StorageType ParseStorageType(ushort storageType)
    {
        return storageType switch
        {
            0 => StorageType.Uncompress,
            256 => StorageType.StreamCompress,
            512 => StorageType.BufferCompress,
            _ => throw new InvalidDataException("File Storage flag invalid."),
        };
    }

    // For versions 7 and up the storage type field changed its size.
    public static StorageType ParseStorageType(byte storageType)
    {
        return storageType switch
        {
            0 => StorageType.Uncompress,
            1 => StorageType.StreamCompress,
            2 => StorageType.BufferCompress,
            _ => throw new InvalidDataException("File Storage flag invalid."),
        };
    }

    public static ushort WriteStorageType(StorageType storageType)
    {
        return storageType switch
        {
            StorageType.Uncompress => 0,
            StorageType.StreamCompress => 256,
            StorageType.BufferCompress => 512,
            _ => throw new InvalidDataException("File storage flag invalid.")
        };
    }

    public static byte WriteStorageTypeByte(StorageType storageType)
    {
        return storageType switch
        {
            StorageType.Uncompress => 0,
            StorageType.StreamCompress => 1,
            StorageType.BufferCompress => 2,
            _ => throw new InvalidDataException("File Storage flag invalid.")
        };
    }

    public static VerificationType ParseVerificationType(byte storageType)
    {
        return storageType switch
        {
            0 => VerificationType.None,
            1 => VerificationType.Crc,
            2 => VerificationType.CrcBlocks,
            3 => VerificationType.Md5Blocks,
            4 => VerificationType.Sha1Blocks,
            _ => throw new InvalidDataException("File verification flag invalid."),
        };
    }

    public static byte WriteVerificationType(VerificationType verificationType)
    {
        return verificationType switch
        {
            VerificationType.None => 0,
            VerificationType.Crc => 1,
            VerificationType.CrcBlocks => 2,
            VerificationType.Md5Blocks => 3,
            VerificationType.Sha1Blocks => 4,
            _ => throw new InvalidDataException("File verification flag invalid."),
        };
    }

    /// <summary>
    /// Writes the file contents to the archiveStream and the fileHash
    /// </summary>
    public static void WriteFileContents(SgaFile file, Stream archiveStream, IncrementalHash fileHash, byte[] buffer)
    {
        using Stream fileContents = file.GetResultStream();

        long remaining = fileContents.Length;

        while (remaining > 0)
        {
            int readSize = (int)Math.Min(buffer.Length, remaining);
            int bytesRead = fileContents.Read(buffer, 0, readSize);

            fileHash.AppendData(buffer.AsSpan(0, bytesRead));
            archiveStream.Write(buffer.AsSpan(0, bytesRead));
            
            remaining -= bytesRead;
        }
    }
}
