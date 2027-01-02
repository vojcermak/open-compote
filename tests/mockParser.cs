using System.ComponentModel.DataAnnotations;
using System.IO.Compression;
using System.IO.Hashing;
using System.Text;
using OpenCompote.SGA.Parsers;

namespace OpenCompote.SGA.Tests;

public class MockParser : ISgaParser
{
    private readonly string _archiveName;
    private readonly List<TestDrive> _drives;
    private readonly List<TestDrive> _expectedTree;

    private Stream? _testStream;

    public static readonly DateTimeOffset FixedTime = new(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public static SgaArchive CreateArchive(SgaMode mode, MockParser mockParser, SgaVersion version = SgaVersion.V2)
    {
        var stream = new MemoryStream();
        return new SgaArchive(stream, mode, version, mockParser, timeProvider: new MockTimeProvider(FixedTime));
    }

    public MockParser(string archiveName ,List<TestDrive> initialTree, List<TestDrive> expectedTree)
    {
        _archiveName = archiveName;
        _drives = initialTree;
        _expectedTree = expectedTree;
    }

    public void Parse(SgaArchive archive, Stream sgaStream)
    {
        _testStream = sgaStream;
        archive._archiveName = _archiveName;

        foreach(var testDrive in _drives)
        {
            var newDrive = new SgaDrive(testDrive.Alias, testDrive.Name, archive);
            archive._drives.Add(testDrive.Name, newDrive);

            ParseTree(testDrive.Folders, testDrive.Files, newDrive, null, archive.Version);
        }
    }

    public void Write(SgaArchive archive, Stream sgaStream)
    {
        Assert.Equal(_expectedTree.Count, archive.Drives.Count);
        
        for (int i = 0; i < archive.Drives.Count; i++){
            Assert_Drive(_expectedTree[i], archive._drives[_expectedTree[i].Name], archive);
        }
    }

    private void ParseTree(List<TestFolder> folders, List<TestFile> files, SgaDrive drive, SgaFolder? parent, SgaVersion version)
    {
        // add all files to the structure.
        foreach(var subfolder in folders)
        {
            SgaFolder folder = new (subfolder.Name, drive, parent);
            if(parent == null)
                drive._entries.Add(subfolder.Name, folder);
            else
                parent._entries.Add(subfolder.Name, folder);
            ParseTree(subfolder.Folders, subfolder.Files, drive, folder, version);
        }

        foreach( var testFile in files)
        {
            uint dataOffset = (uint)_testStream!.Position;
            byte[] inputBytes = Encoding.UTF8.GetBytes(testFile.FileContent);
            uint size = (uint)inputBytes.Length;
            uint compressedSize = 0;
            byte[] storedBytes = inputBytes;

            if(testFile.StorageType == StorageType.Uncompress)
            {
                _testStream.Write(inputBytes);
                compressedSize = size;
            }
            else
            {
                using var compressedStream = new MemoryStream();
                using (var zlib = new ZLibStream(compressedStream, CompressionLevel.Optimal, leaveOpen: true))
                    zlib.Write(inputBytes, 0, inputBytes.Length);
                storedBytes = compressedStream.ToArray();
                _testStream.Write(storedBytes);
                compressedSize = (uint)_testStream.Length - dataOffset;
            }

            uint calculatedCrc = Crc32.HashToUInt32(version > SgaVersion.V5 ? storedBytes : inputBytes);
            uint? crc = testFile.Crc ?? (testFile.IncludeCrc ? calculatedCrc : null);
            SgaFile file;
            if(version >= SgaVersion.V7 && testFile.VerificationType is VerificationType verificationType)
            {
                file = new SgaFile(testFile.Name, testFile.StorageType, verificationType, dataOffset, compressedSize, size, testFile.Modified, crc ?? 0, [], drive, parent);
            }
            else
            {
                file = new SgaFile(testFile.Name, testFile.StorageType, dataOffset, compressedSize, size, testFile.Modified, crc, drive, parent);
            }

            if(parent == null)
                drive._entries.Add(testFile.Name, file);
            else
                parent._entries.Add(testFile.Name, file);
        }
    }

    public static void Assert_Drive(TestDrive expectedDrive, SgaDrive actualDrive, SgaArchive parentArchive)
    {
        Assert.Equal(expectedDrive.Alias, actualDrive.Alias);
        Assert.Equal(expectedDrive.Name, actualDrive.Name);
        Assert.Same(parentArchive, actualDrive.Archive);

        // Folders
        var actualFolders = actualDrive.Contents.OfType<SgaFolder>().OrderBy(f => f.Name).ToList();
        var expectedFolders = expectedDrive.Folders.OrderBy(f => f.Name).ToList();

        Assert.Equal(expectedFolders.Count, actualFolders.Count);

        for (int i = 0; i < actualFolders.Count; i++)
        {
            Assert_Folder(expectedFolders[i], actualFolders[i], null, actualDrive);
        }

        // Files
        var actualFiles = actualDrive.Contents.OfType<SgaFile>().OrderBy(f => f.Name).ToList();
        var expectedFiles = expectedDrive.Files.OrderBy(f => f.Name).ToList();

        Assert.Equal(expectedFiles.Count, actualFiles.Count);

        for (int i = 0; i < actualFiles.Count; i++)
        {
            Assert_File(expectedFiles[i], actualFiles[i], null, actualDrive);
        }

    }

    public static void Assert_Folder(TestFolder expectedFolder, SgaFolder actualFolder, SgaFolder? expectedParent, SgaDrive expectedDrive )
    {
        Assert.Equal(expectedFolder.Name, actualFolder.Name);
        Assert.Same(expectedParent, actualFolder.Parent);
        Assert.Same(expectedDrive, actualFolder.Drive);

        // Folders
        var actualFolders = actualFolder.Contents.OfType<SgaFolder>().OrderBy(f => f.Name).ToList();
        var expectedFolders = expectedFolder.Folders.OrderBy(f => f.Name).ToList();

        Assert.Equal(expectedFolders.Count, actualFolders.Count);

        for (int i = 0; i < actualFolders.Count; i++)
        {
            Assert_Folder(expectedFolders[i], actualFolders[i], actualFolder, expectedDrive);
        }

        // Files
        var actualFiles = actualFolder.Contents.OfType<SgaFile>().OrderBy(f => f.Name).ToList();
        var expectedFiles = expectedFolder.Files.OrderBy(f => f.Name).ToList();

        Assert.Equal(expectedFiles.Count, actualFiles.Count);

        for (int i = 0; i < actualFiles.Count; i++)
        {
            Assert_File(expectedFiles[i], actualFiles[i], actualFolder, expectedDrive);
        }
    }

    public static void Assert_File(TestFile expectedFile, SgaFile actualFile, SgaFolder? expectedParent, SgaDrive expectedDrive)
    {
        byte[] expectedBytes = Encoding.UTF8.GetBytes(expectedFile.FileContent);
        uint expectedSize = (uint)expectedBytes.Length;
        uint expectedCompressedSize = expectedSize;
        byte[] storedBytes = expectedBytes;

        if(expectedFile.StorageType != StorageType.Uncompress)
        {
            var tempStream = new MemoryStream();
            using (var zlib = new ZLibStream(tempStream, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(expectedBytes, 0, expectedBytes.Length);
            }
            storedBytes = tempStream.ToArray();
            expectedCompressedSize = (uint)storedBytes.Length;
        }

        Assert.Equal(expectedFile.Name, actualFile.Name);
        Assert.Equal(expectedFile.StorageType, actualFile.StorageType);
        Assert.Equal(expectedFile.Modified, actualFile.Modified);
        Assert.Equal(expectedSize, actualFile.Size);
        Assert.Equal(expectedCompressedSize, actualFile.CompressedSize);
        if(expectedDrive.Archive.Version >= SgaVersion.V7)
            Assert.Equal(expectedFile.VerificationType, actualFile.VerificationType);

        Assert.Same(expectedParent, actualFile.Parent);
        Assert.Same(expectedDrive, actualFile.Drive);

        Stream stream = actualFile.GetResultStream();
        byte[] buffer = new byte [actualFile.Size];

        if(stream != null)
        {
            if(stream.CanSeek)
                stream.Position = 0;

            if(actualFile.StorageType != StorageType.Uncompress)
            {
                using var zLib = new ZLibStream(stream, CompressionMode.Decompress);
                zLib.ReadExactly(buffer);
            }
            else
                stream.ReadExactly(buffer);

        }

        uint crc = Crc32.HashToUInt32(expectedDrive.Archive.Version > SgaVersion.V5 ? storedBytes : buffer);
        string actualContents = Encoding.Default.GetString(buffer);

        Assert.Equal(crc, actualFile.Crc ?? 0);
        Assert.Equal(expectedFile.FileContent, actualContents);
    }
}

public class TestDrive
{
    public required string Name {get; set;}
    public required string Alias {get; set;}
    public List<TestFolder> Folders {get; set;} = [];
    public List<TestFile> Files {get; set;} = [];
}

public class TestFolder
{
    public required string Name {get; set;}
    public List<TestFolder> Folders {get; set;} = [];
    public List<TestFile> Files {get; set;} = [];
}

public class TestFile
{
    public required string Name {get; set;}
    public StorageType StorageType {get; set;} = StorageType.Uncompress;
    public VerificationType? VerificationType {get; set;} = null;
    public bool IncludeCrc {get; set;} = true;
    public uint? Crc {get; set;}
    public DateTimeOffset Modified {get; set;} = MockParser.FixedTime;
    public string FileContent {get; set;} = "";
}