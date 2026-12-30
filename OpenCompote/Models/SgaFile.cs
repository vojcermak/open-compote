using System.IO.Compression;
using System.IO.Hashing;
using System.Security.Cryptography;
using OpenCompote.SGA.CustomStreams;

namespace OpenCompote.SGA;

/// <summary>
/// Represents a file within a SGA archive.
/// </summary>
public class SgaFile: SgaEntry
{
    private readonly bool _isInStream = false;
    private readonly uint _dataOffset;
    private readonly byte[] _hashArray = [];
    private Stream? _fileContents;
    private bool _isOpen = false;
    private bool _hasChanged = false;
    private StorageType _storageType;
    private VerificationType? _verificationType;
    private uint _size;
    private uint _compressedSize;
    private DateTimeOffset? _modified;
    private uint? _crc;

    /// <summary>
    /// Gets or sets the file storage type.
    /// </summary>
    /// <exception cref="ObjectDisposedException">This file was deleted or the parent archive has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The archive is opened in read-only mode.</exception>
    /// <exception cref="IOException">The entry is currently open for writing and storage type cannot be changed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The new value is not a valid option for StorageType.</exception>
    public StorageType StorageType
    {
        get
        {
            ThrowIfDeleted();
            return _storageType;
        }
        set
        {
            ThrowIfDeleted();
            if(Drive!.Archive.Mode == SgaMode.Read)
                throw new InvalidOperationException("Writing is not supported.");
            if(_isOpen)
                throw new IOException("Cannot change Storage type when file is open.");
            if(!Enum.IsDefined(value))
                throw new ArgumentOutOfRangeException(nameof(value));
            if(_storageType == value)
                return;

            SetupFileContents();

            if(value == StorageType.Uncompress)
            {
                _fileContents = DecompressFileContents();
            }
            else if(_storageType == StorageType.Uncompress)
            {
                _fileContents = CompressFileContents();
            }

            _compressedSize = (uint)_fileContents!.Length;
            _hasChanged = true;
            _storageType = value;
        }
    }

    /// <summary>
    /// Gets or sets the file verification type.
    /// </summary>
    /// <exception cref="ObjectDisposedException">This file was deleted or the parent archive has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The archive is opened in read-only mode.</exception>
    /// <exception cref="IOException">The entry is currently open for writing and verification type cannot be changed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The new value is <see langword="null"/> or is not a valid option for <see cref="SGA.VerificationType"/>.</exception>
    /// <remarks>
    /// This value is available only for SGA <see cref="SgaVersion.V7"/> and newer archives. Older archive versions does not support verification type.
    /// Accessing this property on unsupported versions will always return <see langword="null"/>.
    /// </remarks>
    public VerificationType? VerificationType
    {
        get{
            ThrowIfDeleted();
            return _verificationType;
        }

        set{
            ThrowIfDeleted();
            if(Drive!.Archive.Mode == SgaMode.Read)
                throw new InvalidOperationException("Writing is not supported.");
            if(_isOpen)
                throw new IOException("Cannot change verification type when file is open.");
            if(Drive.Archive.Version < SgaVersion.V7)
                throw new NotSupportedException("Verification type is only supported for SGA V7 and newer.");
            if(value is null || !Enum.IsDefined((VerificationType)value))
                throw new ArgumentOutOfRangeException(nameof(value));
            if(_verificationType == value)
                return;
            
            _hasChanged = true;
            _verificationType = value;
        }
    }

    /// <summary>
    /// Gets the compressed size in bytes, of the file in the archive.
    /// </summary>
    /// <exception cref="ObjectDisposedException">This file was deleted or the parent archive has been disposed.</exception>
    public uint CompressedSize
    {
        get
        {
            ThrowIfDeleted();
            return _compressedSize;
        }
    }

    /// <summary>
    /// Gets the uncompressed size in bytes, of the file in the archive.
    /// </summary>
    /// <exception cref="ObjectDisposedException">This file was deleted or the parent archive has been disposed.</exception>
    public uint Size
    {
        get
        {
            ThrowIfDeleted();
            return _size;
        }
    }
     
    /// <summary>
    /// Gets or sets the last write time of the file in the archive (UTC).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The value is always represented in UTC (offset <c>+00:00</c>).
    /// </para>
    /// <para>
    /// This property will be <see langword="null"/> when opening an SGA V2 archive without file metadata present.
    /// </para>
    /// <para>
    /// Modified is automatically set when you create a new file and every time the changed file stream is disposed.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">This file was deleted or the parent archive has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The archive is opened in read-only mode.</exception>
    public DateTimeOffset? Modified {
        get
        {
            ThrowIfDeleted();
            return _modified;
        }
        set
        {
            ThrowIfDeleted();
            if(Drive!.Archive.Mode == SgaMode.Read)
                throw new InvalidOperationException("Writing is not supported.");
            _modified = value;
        }
    }

    /// <summary>
    /// Get the CRC(Cyclic redundant check) of the file. Only loaded when present in the archive. If the crc in newly open archive this property will be <see langword="null"/>.
    /// CRC is automatically calculated for sga versions which are using CRCs. CRCs are not automatically check when file is opened, but you can check the your self by opening the file.
    /// </summary>
    /// <remarks>
    /// For sga versions <see cref="SgaVersion.V5"/> and lower the crc is the CRC of the uncompressed file contents. 
    /// For Sga versions <see cref="SgaVersion.V7"/> and higher the crc is the CRC of the compressed file contents.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">This file was deleted or the parent archive has been disposed.</exception>
    public uint? Crc
    {
        get
        {
            ThrowIfDeleted();
            return _crc;
        }
    }

    internal SgaFile(string name, StorageType storageType, VerificationType verificationType, SgaDrive drive, SgaFolder? parent)
    {   
        Drive = drive;
        _name = name;
        _storageType = storageType;
        // If the archive is from a version which does not support verification type set it to null, else set it to provided value.
        _verificationType = drive.Archive.Version >= SgaVersion.V7 ? verificationType : null;
        Parent = parent;
        _modified = drive.Archive._timeProvider.GetLocalNow();
        _crc = 0;
    }

    /// <summary>
    /// SGA V2-V5 Constructor
    /// </summary>
    internal SgaFile(
        string name, 
        StorageType type,
        uint dataOffset,
        uint compressedSize,
        uint size,
        DateTimeOffset? modified,
        uint? crc,
        SgaDrive drive,
        SgaFolder? parent
    )
    {
        _dataOffset = dataOffset;
        _name = name;
        _storageType = type;
        _compressedSize = compressedSize;
        _size = size;
        Drive = drive;
        Parent = parent;
        _modified = modified;
        _crc = crc;
        _isInStream = true;
    }

    /// <summary>
    /// SGA V7+ Constructor
    /// </summary>
    internal SgaFile(
        string name,
        StorageType type,
        VerificationType verificationType,
        uint dataOffset,
        uint compressedSize,
        uint size,
        DateTimeOffset modified,
        uint crc,
        byte[] hashes,
        SgaDrive drive,
        SgaFolder? parent
    )
    {
        _dataOffset = dataOffset;
        _name = name;
        _storageType = type;
        _verificationType = verificationType;
        _compressedSize = compressedSize;
        _size = size;
        Drive = drive;
        Parent = parent;
        _modified = modified;
        _crc = crc;
        _hashArray = hashes;
        _isInStream = true;
    }

    /// <summary>
    /// Opens the file and gets the file contents.
    /// </summary>
    /// <returns>
    /// Read only <see cref="Stream"/> when the parent archive is open in <see cref="SgaMode.Read"/> mode or writable <see cref="Stream"/> when the parent archive 
    /// is open in <see cref="SgaMode.Create"/> or <see cref="SgaMode.Write"/> mode, with the file contents.
    /// </returns>
    /// <remarks>
    /// In <see cref="SgaMode.Create"/> or <see cref="SgaMode.Write"/> mode the updates to <see cref="Size"/>, <see cref="CompressedSize"/>, 
    /// <see cref="Crc"/> and <see cref="Modified"/> properties are done only when the returned Stream is disposed.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The SGA archive for this file has been disposed, or this file is deleted.</exception>
    /// <exception cref="IOException">The entry is currently open for writing.</exception>
    /// <exception cref="InvalidOperationException">Archive <see cref="SgaMode"/> value is invalid.</exception>
    public Stream Open()
    {   
        ThrowIfDeleted();

        switch (Drive!.Archive.Mode)
        {
            case SgaMode.Read:
                return OpenReadOnly();
            case SgaMode.Create:
            case SgaMode.Write:
                return OpenReadWrite();
            default:
                throw new InvalidOperationException($"Invalid Mode value: {Drive.Archive.Mode}");
        }
    }

    /// <summary>
    /// Validates the file contents against the archive's stored CRC or block hash data.
    /// </summary>
    /// <returns>
    /// <see cref="ValidationStatus.Valid"/> when validation succeeds,
    /// <see cref="ValidationStatus.Invalid"/> when the contents differ,
    /// <see cref="ValidationStatus.NotConfigured"/> when validation is disabled,
    /// or <see cref="ValidationStatus.NotSupported"/> when validation cannot be performed.
    /// </returns>
    /// <remarks>
    /// SGA archives before <see cref="SgaVersion.V7"/> use the CRC-32 value if the <see cref="Crc"/> property is present.
    /// V7 and newer archives use the configured <see cref="VerificationType"/>, which may validate the entire file or individual blocks.
    /// Validation is not supported if the file or the <see cref="SgaArchive.BlockSize"/> changed, verification data is missing.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">This file was deleted or the parent archive has been disposed.</exception>
    public ValidationStatus Validate()
    {
        ThrowIfDeleted();

        if(_hasChanged ||
           Drive!.Archive.Version < SgaVersion.V7 && Crc == null ||
           Drive!.Archive.Version >= SgaVersion.V7 && VerificationType == null ||
           Drive!.Archive.Version >= SgaVersion.V7 && Drive!.Archive.BlockSizeChanged ||
           Drive!.Archive.Version >= SgaVersion.V7 && VerificationType == SGA.VerificationType.Crc && Crc == null
        )
            return ValidationStatus.NotSupported;
        
        if(Drive!.Archive.Version < SgaVersion.V7)
        {
            Stream contents = OpenReadOnly();
            
            Crc32 crc = new Crc32();
            crc.Append(contents);

            if(crc.GetCurrentHashAsUInt32() == _crc)
                return ValidationStatus.Valid;
            else
                return ValidationStatus.Invalid;
        }

        switch (VerificationType)
        {
            case SGA.VerificationType.None:
                return ValidationStatus.NotConfigured;
            case SGA.VerificationType.Crc:
                Stream contents = new ReadSubStream(Drive!.Archive._archiveStream, _dataOffset, CompressedSize);
                
                Crc32 crc = new Crc32();
                crc.Append(contents);

                if(crc.GetCurrentHashAsUInt32() == _crc)
                    return ValidationStatus.Valid;
                else
                    return ValidationStatus.Invalid;            
            case SGA.VerificationType.CrcBlocks:
                return ValidateCrcBlocks();
            case SGA.VerificationType.Md5Blocks:
                return ValidateMd5Blocks();
            case SGA.VerificationType.Sha1Blocks:
                return ValidateSha1Blocks();
            default:
                return ValidationStatus.NotSupported;
        }
    }   

    internal Stream GetResultStream()
    {
        if(_isInStream && _fileContents == null)
            return new ReadSubStream(Drive!.Archive._archiveStream, _dataOffset, CompressedSize);
            
        return _fileContents!;    
    }

    internal override void Delete(bool subDelete)
    {
        ThrowIfDeleted();
        
        if(Drive!.Archive.Mode == SgaMode.Read)
            throw new InvalidOperationException("Deleting is not supported in this mode.");
        if(_isOpen)
            throw new IOException("Open file cannot be deleted.");

        if (!subDelete)
        {
            // The filed could either in a parent folder or in a drive, so wee need to remove it from the correct parent. 
            if(Parent != null)
                Parent!._entries.Remove(_name);
            else
                Drive._entries.Remove(_name);
        }

        Parent = null;
        Drive = null;
        
        _fileContents?.Dispose();
    }

    private void SetupFileContents()
    {
        if(_fileContents == null)
        {
            _fileContents = new MemoryStream();

            if (_isInStream)
            {
                var tempStream = new ReadSubStream(Drive!.Archive!._archiveStream, _dataOffset, CompressedSize);;
                tempStream.CopyTo(_fileContents);
                _fileContents.Position = 0;
            }

        }
    }

    private MemoryStream CompressFileContents()
    {
        if(_fileContents == null)
            ArgumentNullException.ThrowIfNull(_fileContents);
        
        _fileContents.Position = 0;
        var compressedStream = new MemoryStream();
        var zLibStream = new ZLibStream(compressedStream, CompressionMode.Compress, true);
        _fileContents.CopyTo(zLibStream);
        
        // Force ZLIB stream to write contents to the compressedStream. 
        // If the zlibStream wouldn`t be closed, bytes would be missing from the end of the compressed stream.
        zLibStream.Dispose();
        compressedStream.Position = 0; // Reset position because CopyTo moves it.
        return compressedStream;
    }

    private MemoryStream DecompressFileContents()
    {
        if(_fileContents == null)
            ArgumentNullException.ThrowIfNull(_fileContents);

        var zLibStream = new ZLibStream(_fileContents, CompressionMode.Decompress, true);
        var decompressedStream = new MemoryStream();
        zLibStream.CopyTo(decompressedStream);
        decompressedStream.Position = 0; // Reset position because CopyTo moves it.
        return decompressedStream;
    }

    private uint CalculateCrc()
    {
        if(_fileContents == null)
            ArgumentNullException.ThrowIfNull(_fileContents);

        _fileContents.Position = 0;

        var crc = new Crc32();
        crc.Append(_fileContents);
        
        return crc.GetCurrentHashAsUInt32();
    }

    private Stream OpenReadOnly()
    {
        ReadSubStream compressed = new ReadSubStream(Drive!.Archive!._archiveStream, _dataOffset, CompressedSize);

        if(StorageType == StorageType.Uncompress)
            return compressed;
        else
            return new ZLibStream(compressed, CompressionMode.Decompress);
    }

    private Stream OpenReadWrite()
    {
        if (_isOpen)
            throw new IOException("Files cannot be opened multiple times in Update/Create mode.");

        SetupFileContents();
        
        if(StorageType != StorageType.Uncompress)
            _fileContents = DecompressFileContents();

        _fileContents ??= new MemoryStream();
        _isOpen = true;
        _hasChanged = true;

        return new WrapperStream(_fileContents, (hasChanged) =>
        {
            _size = (uint)_fileContents.Length;
            
            // In SGA V5 and lower the CRC is the CRC of uncompressed content.
            if(Drive!.Archive!.Version <= SgaVersion.V5)
                _crc = CalculateCrc();


            if(StorageType != StorageType.Uncompress)
                _fileContents = CompressFileContents();

            // In SGA version is bigger the CRC is calculated from compressed content.
            if(Drive!.Archive!.Version > SgaVersion.V5)
                _crc = CalculateCrc();

            _compressedSize = (uint)_fileContents.Length;
            _isOpen = false;

            // Only change the modified time when the contents was modified.
            if(hasChanged)
                _modified = Drive!.Archive!._timeProvider.GetLocalNow();
        });
    }

    private const int MD5_DIGEST_LENGTH = 16;
    private const int CRC_DIGEST_LENGTH = 4;
    private const int SHA1_DIGEST_LENGTH = 20;

    private ValidationStatus ValidateMd5Blocks()
    {
        using Stream contents = new ReadSubStream(Drive!.Archive._archiveStream, _dataOffset, CompressedSize);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);

        byte[] buffer = GC.AllocateUninitializedArray<byte>(32 * 1024);
        Span<byte> blockHash = stackalloc byte[MD5_DIGEST_LENGTH];

        int hashOffset = 0;

        while(contents.Position < contents.Length)
        {
            long remaining = Math.Min((long)Drive!.Archive._blockSize!, contents.Length - contents.Position);

            while (remaining > 0)
            {
                int readSize = (int)Math.Min(buffer.Length, remaining);
                int bytesRead = contents.Read(buffer, 0, readSize);
                hash.AppendData(buffer.AsSpan(0, bytesRead));
                remaining -= bytesRead;
            }

            hash.GetHashAndReset(blockHash);

            Span<byte> ExpectedHash = _hashArray.AsSpan(hashOffset, MD5_DIGEST_LENGTH);
            hashOffset += MD5_DIGEST_LENGTH;
            
            if(!ExpectedHash.SequenceEqual(blockHash))
                return ValidationStatus.Invalid;
        }

        return ValidationStatus.Valid;
    }

    private ValidationStatus ValidateCrcBlocks()
    {
        using Stream contents = new ReadSubStream(Drive!.Archive._archiveStream, _dataOffset, CompressedSize);
        Crc32 hash = new Crc32();

        byte[] buffer = GC.AllocateUninitializedArray<byte>(32 * 1024);
        Span<byte> blockHash = stackalloc byte[CRC_DIGEST_LENGTH];

        int hashOffset = 0;

        while(contents.Position < contents.Length)
        {
            long remaining = Math.Min((long)Drive!.Archive._blockSize!, contents.Length - contents.Position);

            while (remaining > 0)
            {
                int readSize = (int)Math.Min(buffer.Length, remaining);
                int bytesRead = contents.Read(buffer, 0, readSize);
                hash.Append(buffer.AsSpan(0, bytesRead));
                remaining -= bytesRead;
            }

            hash.GetHashAndReset(blockHash);

            Span<byte> ExpectedHash = _hashArray.AsSpan(hashOffset, CRC_DIGEST_LENGTH);
            hashOffset += CRC_DIGEST_LENGTH;
            
            if(!ExpectedHash.SequenceEqual(blockHash))
                return ValidationStatus.Invalid;
        }

        return ValidationStatus.Valid; 
    }

    private ValidationStatus ValidateSha1Blocks()
    {
        using Stream contents = new ReadSubStream(Drive!.Archive._archiveStream, _dataOffset, CompressedSize);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);

        byte[] buffer = GC.AllocateUninitializedArray<byte>(32 * 1024);
        Span<byte> blockHash = stackalloc byte[SHA1_DIGEST_LENGTH];

        int hashOffset = 0;

        while(contents.Position < contents.Length)
        {
            long remaining = Math.Min((long)Drive!.Archive._blockSize!, contents.Length - contents.Position);

            while (remaining > 0)
            {
                int readSize = (int)Math.Min(buffer.Length, remaining);
                int bytesRead = contents.Read(buffer, 0, readSize);
                hash.AppendData(buffer.AsSpan(0, bytesRead));
                remaining -= bytesRead;
            }

            hash.GetHashAndReset(blockHash);

            Span<byte> ExpectedHash = _hashArray.AsSpan(hashOffset, SHA1_DIGEST_LENGTH);
            hashOffset += SHA1_DIGEST_LENGTH;
            
            if(!ExpectedHash.SequenceEqual(blockHash))
                return ValidationStatus.Invalid;
        }

        return ValidationStatus.Valid;
    }

// ----------------------- Extending functions -----------------------

    /// <summary>
    /// Extracts this sgaFile in the archive to a file.
    /// </summary>
    /// <param name="destination">The path of the folder to which will this file be exported.</param>
    /// <param name="overwrite">if true, it overwrites an existing file; otherwise, it throws an exception when the file already exists.</param>
    /// <exception cref="ArgumentException">Destination is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ObjectDisposedException">The SGA archive for this file has been disposed, or this file is deleted.</exception>
    /// <exception cref="IOException">The entry is currently open for writing.</exception>
    /// <exception cref="InvalidOperationException">Archive <see cref="SgaMode"/> value is invalid.</exception>
    public void ExtractToFile(string destination, bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);

        Directory.CreateDirectory(destination);
        string filePath = System.IO.Path.Combine(destination, Name);

        using Stream fileContents = Open();
        using FileStream fs = File.Open(filePath,
                                        overwrite ? FileMode.Create : FileMode.CreateNew,
                                        FileAccess.Write);

        fileContents.CopyTo(fs);

        // if the Modified time exists set it to the exported file.
        if(Modified != null)
            File.SetLastWriteTime(filePath, Modified.Value.UtcDateTime);
    }
}
