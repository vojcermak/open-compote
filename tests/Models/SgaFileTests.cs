using System.IO.Compression;
using System.IO.Hashing;
using System.Reflection;
using System.Text;

namespace OpenCompote.SGA.Tests.Models;

public class SgaFileTests
{

    [Fact]
    public void File_ThrowsWhenReadonly()
    {
        using var archive = MockParser.CreateArchive(SgaMode.Read, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", VerificationType = VerificationType.None}]
            }
        ], []));

        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

        Assert.Throws<InvalidOperationException>(() => file.StorageType = StorageType.Uncompress);
        Assert.Throws<InvalidOperationException>(() => file.VerificationType = VerificationType.Crc);
        Assert.Throws<InvalidOperationException>(() => file.Modified = DateTimeOffset.Now);
        Assert.Throws<InvalidOperationException>(file.Delete);
    }

	[Fact]
	public void File_ThrowsWhenDisposed()
	{
		using var archive = MockParser.CreateArchive(SgaMode.Read, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt"}]
            }
        ], []));

        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

		archive.Dispose();

        Assert.Throws<ObjectDisposedException>(() => file.StorageType);
        Assert.Throws<ObjectDisposedException>(() => file.VerificationType);
        Assert.Throws<ObjectDisposedException>(() => file.Size);
        Assert.Throws<ObjectDisposedException>(() => file.CompressedSize);
        Assert.Throws<ObjectDisposedException>(() => file.Modified);
        Assert.Throws<ObjectDisposedException>(() => file.Crc);
        Assert.Throws<ObjectDisposedException>(file.Open);
        Assert.Throws<ObjectDisposedException>(file.Delete);
        Assert.Throws<ObjectDisposedException>(() => file.Validate());
        Assert.Throws<ObjectDisposedException>(() => file.ExtractToFile("output.txt"));
	}

    // ==================== StorageType Tests ====================

	[Theory]
    [InlineData(StorageType.Uncompress, StorageType.Uncompress)]
    [InlineData(StorageType.Uncompress, StorageType.StreamCompress)]
    [InlineData(StorageType.StreamCompress, StorageType.Uncompress)]
    [InlineData(StorageType.StreamCompress, StorageType.BufferCompress)]
	public void File_StorageType_ConvertsExistingContent(StorageType sourceType, StorageType newType)
	{
		string contents = "This is a small file contents.";
		using var archive = MockParser.CreateArchive(SgaMode.Write, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {
					Name = "file1.txt",
					StorageType = sourceType,
					FileContent = contents
				}]
            }
        ], [
			new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {
					Name = "file1.txt",
					StorageType = newType,
					FileContent = contents
				}]
            }
		]));

        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

		file.StorageType = newType;
		Assert.Equal(newType, file.StorageType);
		
		using var stream = file.Open();
		using var reader = new StreamReader(stream);
		Assert.Equal(contents, reader.ReadToEnd());
	}
	
	[Theory]
	[InlineData(null, typeof(InvalidOperationException))]
	[InlineData((StorageType)69, typeof(ArgumentOutOfRangeException))]
	public void File_StorageType_ConvertToInvalidThrows(StorageType? invalidType, Type exception)
	{
        using var archive = MockParser.CreateArchive(SgaMode.Write, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt"}]
            }
        ], [
			new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt"}]
            }
		]));

		var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

		Assert.Throws(exception, ()=> file.StorageType = (StorageType)invalidType!);
	}

    // ==================== Open Tests ====================

	[Theory]
    [InlineData(StorageType.Uncompress)]
	[InlineData(StorageType.StreamCompress)]
	[InlineData(StorageType.BufferCompress)]
	public void File_Open_ReadOnlyContent(StorageType storageType)
	{
        string contents = "This is a file contents.";
		using var archive = MockParser.CreateArchive(SgaMode.Read, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", StorageType = storageType, FileContent = contents}]
            }
        ], []));

        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

		using var stream = file.Open();
		using var reader = new StreamReader(stream);

		Assert.Equal(contents, reader.ReadToEnd());
		Assert.False(stream.CanWrite);
	}

	[Theory]
    [InlineData(StorageType.Uncompress)]
	[InlineData(StorageType.StreamCompress)]
	[InlineData(StorageType.BufferCompress)]
	public void File_Open_ReadWriteContents(StorageType storageType)
	{
        string contents = "This is a file contents.";
		using var archive = MockParser.CreateArchive(SgaMode.Write, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", StorageType = storageType, FileContent = contents}]
            }
        ], [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", StorageType = storageType, FileContent = contents}]
            }
        ]));

        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

		using var stream = file.Open();
		using var reader = new StreamReader(stream);

		Assert.Equal(contents, reader.ReadToEnd());
		Assert.True(stream.CanWrite);
	}

    [Theory]
    [InlineData(SgaVersion.V5)]
    [InlineData(SgaVersion.V7)]
    public void File_OpenWrite_UpdatesMetadataWhenClosed(SgaVersion version)
    {
        string contents = "This is a new content.";
        using var archive = MockParser.CreateArchive(SgaMode.Write, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", StorageType = StorageType.StreamCompress, FileContent = "Existing content."}]
            }
        ], [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", StorageType = StorageType.StreamCompress, FileContent = contents}]
            }
        ]), version);

        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

        using (var stream = file.Open())
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(contents);
        }

        byte[] uncompressedBytes = Encoding.UTF8.GetBytes(contents);
        using var compressedStream = new MemoryStream();
        using (var compressor = new ZLibStream(compressedStream, CompressionLevel.Optimal, leaveOpen: true))
            compressor.Write(uncompressedBytes);
        byte[] compressedBytes = compressedStream.ToArray();
        uint expectedCrc = Crc32.HashToUInt32(version > SgaVersion.V5 ? compressedBytes : uncompressedBytes);

        Assert.Equal((uint)22, file.Size);
        Assert.Equal((uint)compressedBytes.Length, file.CompressedSize);
        Assert.Equal(expectedCrc, file.Crc);
        Assert.Equal(MockParser.FixedTime, file.Modified);
    }

	[Fact]
	public void File_OpenWrite_RejectsMultipleOpenStreams()
	{
		string contents = "This is a new content.";
		using var archive = MockParser.CreateArchive(SgaMode.Write, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", FileContent = contents}]
            }
        ], [
			new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", FileContent = contents}]
            }
		]));

		var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

		using var stream = file.Open();

		Assert.Throws<IOException>(() => file.Open());
		Assert.Throws<IOException>(() => file.StorageType = StorageType.StreamCompress);
		Assert.Throws<IOException>(() => file.VerificationType = VerificationType.Crc);
		Assert.Throws<IOException>(() => file.Delete());
	}

    // ====================== Validate Tests ======================

    [Theory]
    [InlineData(SgaVersion.V2, StorageType.Uncompress)]
    [InlineData(SgaVersion.V5, StorageType.StreamCompress)]
    public void File_Validate_ReturnsValidForMatchingLegacyCrc(SgaVersion version, StorageType storageType)
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Read,
            version,
            new TestFile { Name = "file.txt", StorageType = storageType, FileContent = "validated contents" });
        var file = GetOnlyFile(archive);

        Assert.Equal(ValidationStatus.Valid, file.Validate());
    }

    [Fact]
    public void File_Validate_ReturnsInvalidForMismatchedLegacyCrc()
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Read,
            SgaVersion.V5,
            new TestFile { Name = "file.txt", FileContent = "validated contents", Crc = 0xDEADBEEF });
        var file = GetOnlyFile(archive);

        Assert.Equal(ValidationStatus.Invalid, file.Validate());
    }

    [Fact]
    public void File_Validate_ReturnsNotSupportedWhenLegacyCrcIsMissing()
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Read,
            SgaVersion.V2,
            new TestFile { Name = "file.txt", FileContent = "validated contents", IncludeCrc = false });
        var file = GetOnlyFile(archive);

        Assert.Equal(ValidationStatus.NotSupported, file.Validate());
    }

    [Fact]
    public void File_Validate_ReturnsNotConfiguredWhenV7VerificationIsNone()
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Read,
            SgaVersion.V7,
            new TestFile { Name = "file.txt", VerificationType = VerificationType.None, FileContent = "validated contents" });
        var file = GetOnlyFile(archive);

        Assert.Equal(ValidationStatus.NotConfigured, file.Validate());
    }

    [Fact]
    public void File_Validate_ReturnsValidForMatchingV7Crc()
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Read,
            SgaVersion.V7,
            new TestFile { Name = "file.txt", StorageType = StorageType.StreamCompress, VerificationType = VerificationType.Crc, FileContent = "validated contents" });
        var file = GetOnlyFile(archive);

        Assert.Equal(ValidationStatus.Valid, file.Validate());
    }

    [Fact]
    public void File_Validate_ReturnsInvalidForMismatchedV7Crc()
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Read,
            SgaVersion.V7,
            new TestFile { Name = "file.txt", VerificationType = VerificationType.Crc, FileContent = "validated contents", Crc = 0xDEADBEEF });
        var file = GetOnlyFile(archive);

        Assert.Equal(ValidationStatus.Invalid, file.Validate());
    }

    [Fact]
    public void File_Validate_ReturnsNotSupportedWhenV7VerificationIsMissing()
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Read,
            SgaVersion.V7,
            new TestFile { Name = "file.txt", FileContent = "validated contents" });
        var file = GetOnlyFile(archive);

        Assert.Equal(ValidationStatus.NotSupported, file.Validate());
    }

    [Fact]
    public void File_Validate_ReturnsNotSupportedWhenFileHasChanged()
    {
        var initial = new TestFile { Name = "file.txt", VerificationType = VerificationType.None, FileContent = "validated contents" };
        var expected = new TestFile { Name = "file.txt", VerificationType = VerificationType.Crc, FileContent = "validated contents" };
        using var archive = CreateArchiveWithFile(SgaMode.Write, SgaVersion.V7, initial, expected);
        var file = GetOnlyFile(archive);

        file.VerificationType = VerificationType.Crc;

        Assert.Equal(ValidationStatus.NotSupported, file.Validate());
    }

    [Fact]
    public void File_Validate_ReturnsNotSupportedWhileWritableStreamIsOpen()
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Write,
            SgaVersion.V7,
            new TestFile { Name = "file.txt", VerificationType = VerificationType.Crc, FileContent = "validated contents" });
        var file = GetOnlyFile(archive);

        using var stream = file.Open();

        Assert.Equal(ValidationStatus.NotSupported, file.Validate());
    }

    // ================= VerificationType Property Tests =================

    [Theory]
    [InlineData(VerificationType.None)]
    [InlineData(VerificationType.Crc)]
    [InlineData(VerificationType.CrcBlocks)]
    [InlineData(VerificationType.Md5Blocks)]
    [InlineData(VerificationType.Sha1Blocks)]
    public void File_VerificationType_CanBeSet(VerificationType verificationType)
    {
        var initial = new TestFile { Name = "file.txt", VerificationType = VerificationType.None };
        var expected = new TestFile { Name = "file.txt", VerificationType = verificationType };
        using var archive = CreateArchiveWithFile(SgaMode.Write, SgaVersion.V7, initial, expected);
        var file = GetOnlyFile(archive);

        file.VerificationType = verificationType;

        Assert.Equal(verificationType, file.VerificationType);
    }

    [Fact]
    public void File_VerificationType_CanBeCleared()
    {
        var initial = new TestFile { Name = "file.txt", VerificationType = VerificationType.None };
        var expected = new TestFile { Name = "file.txt" };
        using var archive = CreateArchiveWithFile(SgaMode.Write, SgaVersion.V7, initial, expected);
        var file = GetOnlyFile(archive);

        file.VerificationType = null;

        Assert.Null(file.VerificationType);
    }

    [Fact]
    public void File_VerificationType_RejectsInvalidValue()
    {
        using var archive = CreateArchiveWithFile(
            SgaMode.Write,
            SgaVersion.V7,
            new TestFile { Name = "file.txt", VerificationType = VerificationType.None });
        var file = GetOnlyFile(archive);

        Assert.Throws<ArgumentOutOfRangeException>(() => file.VerificationType = (VerificationType)69);
        Assert.Equal(VerificationType.None, file.VerificationType);
    }

    // ==================== ExtractToFile Tests ====================

	[Fact]
	public void File_ExtractToFile_WritesDecompressedContent()
	{
		string contents = "This is a file contents.";
		using var archive = MockParser.CreateArchive(SgaMode.Read, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", FileContent = contents}]
            }
        ], []));

		var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

		string destination = Path.Combine(Path.GetTempPath(), $"open-compote-{Guid.NewGuid():N}");

		try
		{
			file.ExtractToFile(destination);

			Assert.Equal(contents, File.ReadAllText(Path.Combine(destination, file.Name)));
		}
		finally
		{
			if (Directory.Exists(destination))
				Directory.Delete(destination, true);
		}
	}

	[Fact]
	public void File_ExtractToFile_ThrowsWhenDestinationFileExistsWithoutOverwrite()
	{
		string contents = "This is a file contents.";
		using var archive = MockParser.CreateArchive(SgaMode.Read, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {Name = "file1.txt", FileContent = contents}]
            }
        ], []));

		string destination = Path.Combine(Path.GetTempPath(), $"open-compote-{Guid.NewGuid():N}");

		var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

		try
		{
			Directory.CreateDirectory(destination);
			File.WriteAllText(Path.Combine(destination, file.Name), "old content");

			Assert.Throws<IOException>(() => file.ExtractToFile(destination));
		}
		finally
		{
			if (Directory.Exists(destination))
				Directory.Delete(destination, true);
		}
	}

    // ==================== Delete Tests ====================

    [Fact]
    public void File_Delete_FromFolderRemovesFileAndInvalidatesIt()
	{
        string contents = "This is a small file contents.";
        using var archive = MockParser.CreateArchive(SgaMode.Write, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Folders = [
                    new TestFolder {
                        Name = "folder",
                        Files = [
                            new TestFile {
                                Name = "file1.txt",
                                FileContent = contents
                            }
                        ]
                    }
                ],
            }
        ], [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Folders = [new TestFolder {Name = "folder"}]
            }
        ]));

        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var folder = Assert.IsType<SgaFolder>(drive.Contents.Single());
        var file = Assert.IsType<SgaFile>(folder.Contents.Single());

        file.Delete();

        Assert.Empty(folder.Contents);
        Assert.Null(file.Parent);
        Assert.Null(file.Drive);
        Assert.Throws<ObjectDisposedException>(() => file.Name);
        Assert.Throws<ObjectDisposedException>(() => file.Path);
        Assert.Throws<ObjectDisposedException>(() => file.StorageType);
        Assert.Throws<ObjectDisposedException>(() => file.VerificationType);
        Assert.Throws<ObjectDisposedException>(() => file.Size);
        Assert.Throws<ObjectDisposedException>(() => file.CompressedSize);
        Assert.Throws<ObjectDisposedException>(() => file.Modified);
        Assert.Throws<ObjectDisposedException>(() => file.Crc);
        Assert.Throws<ObjectDisposedException>(() => file.Open());
        Assert.Throws<ObjectDisposedException>(() => file.Delete());
        Assert.Throws<ObjectDisposedException>(() => file.Validate());
    }

    [Fact]
    public void File_Delete_FromDriveRemovesFileAndInvalidatesIt()
    {
        string contents = "This is a small file contents.";
        using var archive = MockParser.CreateArchive(SgaMode.Write, new("archive", [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias",
                Files = [new TestFile {
                    Name = "file1.txt",
                    FileContent = contents
                }]
            }
        ], [
            new TestDrive
            {
                Name = "Drive",
                Alias = "alias"
            }
        ]));    

        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        var file = Assert.IsType<SgaFile>(drive.Contents.Single());

        file.Delete();

        Assert.Empty(drive.Contents);
        Assert.Null(file.Parent);
        Assert.Null(file.Drive);
        Assert.Throws<ObjectDisposedException>(() => file.Name);
        Assert.Throws<ObjectDisposedException>(() => file.Path);
        Assert.Throws<ObjectDisposedException>(() => file.StorageType);
        Assert.Throws<ObjectDisposedException>(() => file.VerificationType);
        Assert.Throws<ObjectDisposedException>(() => file.Size);
        Assert.Throws<ObjectDisposedException>(() => file.CompressedSize);
        Assert.Throws<ObjectDisposedException>(() => file.Modified);
        Assert.Throws<ObjectDisposedException>(() => file.Crc);
        Assert.Throws<ObjectDisposedException>(() => file.Open());
        Assert.Throws<ObjectDisposedException>(() => file.Delete());
        Assert.Throws<ObjectDisposedException>(() => file.Validate());
	}

    private static SgaArchive CreateArchiveWithFile(
        SgaMode mode,
        SgaVersion version,
        TestFile initialFile,
        TestFile? expectedFile = null)
    {
        static TestDrive CreateDrive(TestFile file) => new()
        {
            Name = "Drive",
            Alias = "alias",
            Files = [file]
        };

        return MockParser.CreateArchive(
            mode,
            new MockParser("archive", [CreateDrive(initialFile)], [CreateDrive(expectedFile ?? initialFile)]),
            version);
    }

    private static SgaFile GetOnlyFile(SgaArchive archive)
    {
        var drive = Assert.IsType<SgaDrive>(archive.GetDrive("Drive"));
        return Assert.IsType<SgaFile>(drive.Contents.Single());
    }
}