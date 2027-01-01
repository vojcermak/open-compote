using OpenCompote.SGA.Parsers;

namespace OpenCompote.SGA;

/// <summary>
/// Represents the open SGA archive file itself.
/// </summary>
public class SgaArchive: IDisposable
{
    internal readonly Dictionary<string, SgaDrive> _drives;
    private readonly IReadOnlyCollection<SgaDrive> _driveCollection;
    private bool _isDisposed;
    private readonly bool _leaveOpen;
    private readonly ISgaParser _parser;
    private readonly SgaMode _mode;
    internal string _archiveName;
    internal DateTimeOffset? _lastModified = null;
    internal uint? _blockSize = null;
    internal readonly Stream _archiveStream;
    internal readonly TimeProvider _timeProvider;

    /// <summary>
    /// Gets the Mode in which the archive was opened.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The archive was already closed.</exception>
    public SgaMode Mode
    {
        get
        {
            ThrowIfDisposed();
            return _mode;
        }
    }
    
    /// <summary>
    /// Gets the version of the SGA archive.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The archive was already closed.</exception>
    public SgaVersion Version
    {
        get
        {
            ThrowIfDisposed();
            return field;
        }
    }

    /// <summary>
    /// Gets or sets the name of the SGA archive.
    /// </summary>
    /// <exception cref="InvalidOperationException">Setter throws this exception when the archive was opened in read-only mode.</exception>
    /// <exception cref="ObjectDisposedException">The archive was already closed.</exception>
    public string ArchiveName
    {
        get
        {
            ThrowIfDisposed();
            return _archiveName;
        }
        set
        {
            ThrowIfDisposed();
            if(_mode == SgaMode.Read)
                throw new InvalidOperationException("Cannot write to an archive opened in read-only mode.");
            _archiveName = value;
        }
    }

    /// <summary>
    /// Gets the collection of SGA Drives currently in the archive.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The archive was already closed.</exception>
    public IReadOnlyCollection<SgaDrive> Drives
    {
        get {
            ThrowIfDisposed();
            return _driveCollection;
        }
    }

    /// <summary>
    /// Gets the UTC date and time when the archive was last modified, or <see langword="null"/> when the timestamp is unavailable.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The archive was already closed.</exception>
    /// <remarks>
    /// This value is available only for SGA <see cref="SgaVersion.V5"/> archives. Other archive versions do not store 
    /// the archive-level timestamp.
    /// </remarks>
    public DateTimeOffset? LastModified
    {
        get{
           ThrowIfDisposed();
           return _lastModified; 
        }
    }

    /// <summary>
    /// Gets or sets the archive block size.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The archive was already closed.</exception>
    /// <exception cref="InvalidOperationException">Setter throws this exception when the archive was opened in read-only mode.</exception>
    /// <exception cref="NotSupportedException">
    /// Setter throws this exception when you try to set the value to an archive which version does not support file block error correction.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">Setter throws this exception when the new value is <see langword="null"/> or 0.</exception>
    /// <remarks>
    /// This value is available only for SGA <see cref="SgaVersion.V7"/> and newer archives. Older archive versions does not support block size.
    /// Accessing this property on unsupported versions will always return <see langword="null"/>.
    /// </remarks>
    public uint? BlockSize
    {
        get{
           ThrowIfDisposed();
           return _blockSize;
        }
        set{
            ThrowIfDisposed();
            
            if(_mode == SgaMode.Read)
                throw new InvalidOperationException("Cannot write to an archive opened in read-only mode.");
            if(Version < SgaVersion.V7)
                throw new NotSupportedException("Block size is only supported for SGA V7 and newer.");
            if(value is null || value == 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Block size must be greater than zero.");
            
            BlockSizeChanged = true;
            _blockSize = value;
        }
    }

    /// <summary>
    /// Holds the information if the block size changed or not. Needed to invalidate the usage of validate method.
    /// </summary>
    internal bool BlockSizeChanged { get; private set;} = false;

    /// <summary>
    /// Initializes new instance of SgaArchive on the given empty stream in the specific mode, using specific SGA version, specifying whether to leave the stream open. 
    /// </summary>
    /// <remarks>This constructor should be used only for creating a new SGA archive. If you want to just open already existing fle, please use the Open constructor</remarks>
    /// <param name="stream">The stream where the SGA archive is to be stored.</param>
    /// <param name="mode">Mode in which the archive should operate with.</param>
    /// <param name="version">SGA archive version</param>
    /// <param name="parser"></param>
    /// <param name="leaveOpen">true to leave the stream open upon disposing the SgaArchive, otherwise false.</param>
    /// <param name="timeProvider">Used for file modified time assignment. Needed for testing.</param>
    internal SgaArchive(Stream stream, SgaMode mode, SgaVersion version, ISgaParser parser, bool leaveOpen = false, TimeProvider? timeProvider = null)
    {    
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(parser);
        
        if(!stream.CanRead || !stream.CanSeek)
            throw new ArgumentException("stream is not supported");

        if((mode == SgaMode.Write || mode == SgaMode.Create) && !stream.CanWrite)
            throw new ArgumentException("Cannot write to the stream");
        
        _archiveStream = stream;
        _parser = parser;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _mode = mode;
        _archiveName = "";
        _isDisposed = false;
        _leaveOpen = leaveOpen;
        _drives = new Dictionary<string, SgaDrive>(StringComparer.OrdinalIgnoreCase);
        _driveCollection = _drives.Values;
        Version = version;

        if(mode != SgaMode.Create)
            parser.Parse(this, _archiveStream);
    }
    
    /// <summary>
    /// Creates new <see cref="SgaDrive"/> in the archive with the specified <paramref name="alias"/> and <paramref name="name"/>.
    /// </summary>
    /// <param name="alias">Alias of the new drive.</param>
    /// <param name="name">Name of the new drive.</param>
    /// <returns>New SgaDrive object</returns>
    /// <exception cref="InvalidOperationException">Archive was open in read-only mode.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The archive was already closed.</exception>
    public SgaDrive AddDrive(string alias, string name)
    {
        ThrowIfDisposed();
        if(_mode == SgaMode.Read)
            throw new InvalidOperationException("Cannot write to an archive opened in read-only mode.");
        
        ArgumentNullException.ThrowIfNull(alias);

        string trimmedAlias = SgaNameValidator.TrimDriveName(alias);
        string validName = SgaNameValidator.ValidateEntryName(name);
        string trimmedName = SgaNameValidator.TrimDriveName(validName);

        SgaDrive newDrive = new(trimmedAlias, trimmedName, this);
        _drives.Add(trimmedName, newDrive);
        return newDrive;
    }
    
    /// <summary>
    /// Returns first <see cref="SgaDrive"/> with name or alias matching the parameter. If no matching drive is found returns <see langword="null"/>.
    /// </summary>
    /// <param name="driveName"><see cref="SgaDrive.Name"/> or <see cref="SgaDrive.Alias"/> of the Drive.</param>
    /// <returns><see cref="SgaDrive"/> or <see langword="null"/> if no matching drive was found.</returns>
    /// <exception cref="ArgumentNullException">The <paramref name="driveName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The archive was already closed.</exception>
    public SgaDrive? GetDrive(string driveName)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(driveName);

        return _drives.FirstOrDefault((keyPair) => { return keyPair.Key.Equals(driveName, StringComparison.OrdinalIgnoreCase) || keyPair.Value.Alias.Equals(driveName, StringComparison.OrdinalIgnoreCase); }).Value;
    }

    /// <summary>
    /// Gets an existing entry inside of this archive by its absolute path or <see langword="null"/> when an entry with specified path does not exist.
    /// </summary>
    /// <param name="path">Absolute path of the entry.</param>
    /// <returns>Existing <see cref="SgaEntry"/> or <see langword="null"/> when entry with <paramref name="path"/> does not exist.</returns>
    /// <exception cref="ObjectDisposedException">The SGA archive has been disposed.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty string or will be after trimming separators and whitespaces.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public SgaEntry? GetEntry(string path)
    {
        ThrowIfDisposed(); // Test if the folder is deleted.
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Normalize separators and remove leading/trailing ones.
        path = path.Replace('\\', '/').Trim();
        
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        
        int x = path.IndexOf(":/");
        if(x <= 0)
            throw new ArgumentException("Path does not contain any drive name.");

        string driveName = path[..x];
        string entryPath = path[(x+2)..];

        if (!_drives.TryGetValue(driveName, out SgaDrive? selectedDrive))
            return null;

        if(selectedDrive == null || entryPath == "")
            return null;

        return selectedDrive.GetEntry(entryPath);
    }

    /// <summary>
    /// Disposes the SGA archive, writing any pending changes if in create or write mode.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
            return;

        try
        {
            switch (_mode)
            {
                case SgaMode.Read:
                    break;
                case SgaMode.Create:
                    _parser.Write(this, _archiveStream); // When the stream is new i can write directly to the target stream
                    break;
                case SgaMode.Write:

                    // When the archive is changed i need to write to a temp stream first and the move it to the target stream.
                    var writeStream = new MemoryStream();
                    _parser.Write(this, writeStream);

                    // Ensure that both stream positions are at the start of a file.
                    writeStream.Position = 0;
                    _archiveStream.Position = 0;
                    
                    writeStream.CopyTo(_archiveStream); // copies the new contents to the archive stream
                    _archiveStream.SetLength(writeStream.Length); // Force the file length to be the same as the temp length.
                    break;
            }
        }
        finally
        {
            _isDisposed = true;
            if (!_leaveOpen)
                _archiveStream.Dispose();
        }
    }

    internal void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
    }

    // ------------------------ Extending functions ------------------------

    /// <summary>
    /// Extracts All archive <see cref="Drives"/> to a directory specified by <paramref name="destinationFolder"/>.
    /// </summary>
    /// <param name="destinationFolder">The path to the directory to which the archive will be exported.</param>
    /// <param name="overwrite">If the value is true, it overwrites existing files. Else, it throws an exception if a file with the same name already exists.</param>
    /// <remarks>
    /// When exporting drives the drive name is used as the name of the exported directory.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="destinationFolder"/> is invalid path, empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="destinationFolder"/> is <see langword="null"/> </exception>
    /// <exception cref="ObjectDisposedException">Archive is disposed.</exception>
    /// <exception cref="IOException">
    /// One of the <see cref="SgaFile"/> in the archive is currently open for writing and cannot be exported. 
    /// 
    /// -OR-
    /// 
    /// Other IOException occurred, for more info about potential source of the exception see <see cref="Directory.CreateDirectory(string)"/> and <see cref="File.Open(string, FileMode)"/> methods.
    /// </exception>
    /// <exception cref="InvalidOperationException">Archive <see cref="SgaMode"/> value is invalid.</exception>
    public void ExtractToDirectory(string destinationFolder, bool overwrite = false)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFolder);

        foreach(var drive in Drives)
            drive.ExtractToDirectory(destinationFolder, overwrite);
    }

    /// <summary>
    /// Imports the specified directory and its contents into this archive as a new <see cref="SgaDrive"/>.
    /// Subdirectories are imported recursively as folders and files inside the new drive. 
    /// Imported files will use <paramref name="defaultType"/> as their <see cref="SgaFile.StorageType"/>.
    /// </summary>
    /// <param name="dirPath">The path to the directory that will be imported.</param>
    /// <param name="defaultType">The default storage type for imported files.</param>
    /// <returns>New <see cref="SgaDrive"/> containing the imported directory contents.</returns>
    /// <remarks>
    /// <para>
    /// Both the <see cref="SgaDrive.Name"/> and <see cref="SgaDrive.Alias"/> of the new drive are set to the name of the 
    /// <paramref name="dirPath"/> folder.
    /// </para>
    /// <para>Subdirectories are imported recursively, and all imported files use <paramref name="defaultType"/>.</para>
    /// <para>Symbolic links and other <see cref="FileAttributes.ReparsePoint"/> are skipped. Special filesystem
    /// entries, such as named pipes, may fail to import or lock up while being read.</para>
    /// <para>If an exception occurs during the import, entries already imported to the archive before the exception are
    /// not rolled back.</para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="dirPath"/> is empty or whitespace, or the directory name is invalid
    /// or conflicts with an existing entry.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="dirPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">This archive is disposed.</exception>
    /// <exception cref="InvalidOperationException">This archive is open in read-only mode.</exception>
    /// <exception cref="IOException">The directory or one of its entries could not be accessed or imported.</exception>
    public SgaDrive ImportDriveFromDirectory(string dirPath, StorageType defaultType)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(dirPath);

        // The dirPath could be a relative path so we need to cert is to an absolute.
        string absolutePath = Path.GetFullPath(dirPath);

        string? folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(absolutePath));
        SgaDrive newDrive = AddDrive(folderName, folderName);

        foreach(string entry in Directory.EnumerateFileSystemEntries(absolutePath))
        {
            FileAttributes attributes = File.GetAttributes(entry);
            
            // if entry is ReparsePoint(sim-link) skip it.
            if(attributes.HasFlag(FileAttributes.ReparsePoint))
                continue;

            // If entry has directory flag recursively call this function and insert all sub entries.
            if(attributes.HasFlag(FileAttributes.Directory))
                newDrive.ImportFromDirectory(entry, defaultType);
            else
                newDrive.ImportFromFile(entry, defaultType);
        }

        return newDrive;
    }
}
