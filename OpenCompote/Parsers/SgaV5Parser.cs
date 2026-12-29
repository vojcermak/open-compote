using System.Buffers.Binary;
using System.Security.Cryptography;
using OpenCompote.SGA.Parsers.Structs;

namespace OpenCompote.SGA.Parsers;

internal class SgaV5Parser : ISgaParser
{
  // Archive record sizes
    private const int FILE_HEADER_SIZE = 196;
    private const int TOC_HEADER_SIZE = 24;
    private const int DRIVE_SIZE = 138;
    private const int FOLDER_SIZE = 12;
    private const int FILE_SIZE = 22;
    private const int FILE_METADATA_SIZE = 260;

    // Available platform values:
    // Currently only platform 1, aka Intel32 little endian is supported.
    private const int I32_PLATFORM = 1;
    
    // Platform 2, aka Xenon32 big endian is not supported.
    // The value it self is stored as big endian so i need to check it as inverted value.
    // Currently only used to show different exception.
    private const int X32_PLATFORM = 0x02000000;

    /// <summary>
    /// Specifies whether SGA file metadata are present in the archive.
    /// </summary>
    /// <remarks>
    /// This value is determined during parsing and is consistent for the entire archive. During writing is behaves like this:
    /// - <see cref="MetadataState.Present"/> - metadata blocks are written for all files
    /// - <see cref="MetadataState.Missing"/> - no metadata blocks are written
    /// - <c>null</c> → treated as <see cref="MetadataState.Present"/>
    /// </remarks>
    private MetadataState? _metadataState = null;

    public void Parse(SgaArchive archive, Stream sgaStream)
    {
        List<DriveRecord> driveList = new List<DriveRecord>();
        List<FolderRecord> folderList = new List<FolderRecord>();
        List<FileRecord> fileList = new List<FileRecord>();

        sgaStream.Position = 0; // ensure that we are on the start of the file.

        // Read file header
        Span<byte> fileHeader = stackalloc byte[FILE_HEADER_SIZE];
        sgaStream.ReadExactly(fileHeader);

        // Parse file header
        Span<byte> fileHash = fileHeader[12..28];
        archive._archiveName = System.Text.Encoding.Unicode.GetString(fileHeader[28..156]).TrimEnd('\0');
        Span<byte> tocHash = fileHeader[156..172];
        uint tocSize = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[172..176]);
        uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[176..180]);
        uint tocOffset = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[180..184]);
        uint platform = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[184..188]);
        BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[188..192]);
        archive._lastModified = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[192..196]));

        if(platform == X32_PLATFORM)
            throw new NotImplementedException("Archives targeting Xenon-32(X32) platform are not supported.");
        if(platform != I32_PLATFORM)
            throw new InvalidDataException($"Invalid SGA platform value '{platform}'.");

        if(dataOffset != FILE_HEADER_SIZE)
            throw new InvalidDataException("Data offset invalid.");

        // TOC offset is invalid when the offset points before the data offset or
        // when the offset or some kind of the toc is outside of the file stream.
        if(tocOffset < dataOffset || tocOffset + tocSize > sgaStream.Length)
            throw new InvalidDataException("TOC offset invalid.");

        byte[]? generatedFileHash = ParserUtils.HashMD5(sgaStream, sgaStream.Length-sgaStream.Position, "E01519D6-2DB7-4640-AF54-0A23319C56C3"u8);
        if(generatedFileHash == null || !fileHash.SequenceEqual(generatedFileHash))
            throw new InvalidDataException("File hash invalid.");
        
        // Read toc
        Span<byte> toc = stackalloc byte[(int)tocSize];
        sgaStream.Position = tocOffset;
        sgaStream.ReadExactly(toc);

        // Calculate TOC hash
        using var tocHashFunction = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        tocHashFunction.AppendData("DFC9AF62-FC1B-4180-BC27-11CCE87D3EFF"u8);
        tocHashFunction.AppendData(toc);
        
        Span<byte> calculatedHash = stackalloc byte[16];
        int byteCount = tocHashFunction.GetHashAndReset(calculatedHash);

        // Validate TOC hash
        if(byteCount != 16 || !tocHash.SequenceEqual(calculatedHash))
            throw new InvalidDataException("Toc hash invalid.");

        // Read TOC header
        uint driveOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[..4]);
        ushort driveCount = BinaryPrimitives.ReadUInt16LittleEndian(toc[4..6]);
        uint folderOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[6..10]);
        ushort folderCount = BinaryPrimitives.ReadUInt16LittleEndian(toc[10..12]);
        uint fileOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[12..16]);
        ushort fileCount = BinaryPrimitives.ReadUInt16LittleEndian(toc[16..18]);
        uint nameListOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[18..22]);
        ushort nameCount = BinaryPrimitives.ReadUInt16LittleEndian(toc[22..24]);

        // Validating TOC offsets.
        if(driveOffset != TOC_HEADER_SIZE)
            throw new InvalidDataException("TOC Drive offset invalid.");
        
        if(folderOffset != TOC_HEADER_SIZE + (DRIVE_SIZE * driveCount))
            throw new InvalidDataException("TOC folder offset invalid.");

        if(fileOffset != TOC_HEADER_SIZE + (DRIVE_SIZE * driveCount) + (FOLDER_SIZE * folderCount))
            throw new InvalidDataException("TOC file offset invalid.");

        if(nameListOffset != TOC_HEADER_SIZE + (DRIVE_SIZE * driveCount) + (FOLDER_SIZE * folderCount) + (FILE_SIZE * fileCount))
            throw new InvalidDataException("TOC name offset invalid.");

        int currentTocOffset = TOC_HEADER_SIZE;

        // Read drive definitions
        for (int i = 0; i < driveCount; i++)
        {
            DriveRecord internalDrive = new DriveRecord(
                System.Text.Encoding.UTF8.GetString(toc[currentTocOffset..(currentTocOffset + 64)]).TrimEnd('\0'),
                System.Text.Encoding.UTF8.GetString(toc[(currentTocOffset + 64)..(currentTocOffset + 128)]).TrimEnd('\0'),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 128)..(currentTocOffset + 130)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 130)..(currentTocOffset + 132)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 132)..(currentTocOffset + 134)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 134)..(currentTocOffset + 136)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 136)..(currentTocOffset + 138)])
            );

            driveList.Add(internalDrive);
            currentTocOffset += DRIVE_SIZE;
        }

        // Read folder definitions
        for (int i = 0; i < folderCount; i++)
        {
            FolderRecord folder = new FolderRecord(
                BinaryPrimitives.ReadUInt32LittleEndian(toc[currentTocOffset..(currentTocOffset + 4)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 4)..(currentTocOffset + 6)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 6)..(currentTocOffset + 8)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 8)..(currentTocOffset + 10)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 10)..(currentTocOffset + 12)])
            );

            folderList.Add(folder);
            currentTocOffset += FOLDER_SIZE;
        }

        // Read file definitions
        for (int i = 0; i < fileCount; i++)
        {
            uint nameOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[currentTocOffset..(currentTocOffset + 4)]);
            uint rawDataOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 4)..(currentTocOffset + 8)]);
            uint compressSize = BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 8)..(currentTocOffset + 12)]);
            uint decompressSize = BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 12)..(currentTocOffset + 16)]);
            uint modified = BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 16)..(currentTocOffset + 20)]);
            ushort storageType = BinaryPrimitives.ReadUInt16LittleEndian(toc[(currentTocOffset + 20)..(currentTocOffset + 22)]);

            var file = new FileRecord(nameOffset, ParserUtils.ParseStorageType(storageType), rawDataOffset + dataOffset, compressSize, decompressSize, modified);
            fileList.Add(file);
            currentTocOffset += FILE_SIZE; // only add the 3 last reads to the offset;
        }

        // build the archive tree 
        foreach (DriveRecord driveRecord in driveList)
        {
            // Basic validation of Folder/File offset of the Drive record.
            // First folder must always be inside of the folder list, because all drives must have at least one folder(root folder)
            if(driveRecord.FirstFolder >= folderList.Count)
                throw new InvalidDataException("Drive FirstFolder index is out of range.");
            
            // Last folder must be bigger then the FirstFolder and must be smaller or equal to drive count.
            if(driveRecord.LastFolder <= driveRecord.FirstFolder || driveRecord.LastFolder > folderList.Count)
                throw new InvalidDataException("Drive LastFolder index is out of range.");

            if(driveRecord.FirstFile > fileList.Count)
                throw new InvalidDataException("Drive FirstFile index is out of range.");
            
            if(driveRecord.LastFile < driveRecord.FirstFile || driveRecord.LastFile > fileList.Count)
                throw new InvalidDataException("Drive LastFile index is out of range.");
            
            // Root folder always must be Greater then or equal to the FirstFolder and Smaller then the LastFolder.
            if(driveRecord.RootFolder < driveRecord.FirstFolder || driveRecord.RootFolder >= driveRecord.LastFolder)
                throw new InvalidDataException("Drive RootFolder index is out of range.");

            SgaDrive newDrive = new SgaDrive(driveRecord.DriveAlias, driveRecord.DriveName, archive);
            archive._drives.Add(driveRecord.DriveName, newDrive);

            Queue<Tuple<FolderRecord, SgaFolder?, bool>> stack = new ();
            stack.Enqueue(new (folderList[driveRecord.RootFolder], null, true));

            while(stack.Count > 0)
            {
                var item = stack.Dequeue();
                FolderRecord currentRecord = item.Item1;
                SgaFolder? parent = item.Item2;
                bool isRoot = item.Item3;

                // Basic validation of the Folder/File records in the current record.
                if(currentRecord.FirstFolder > folderList.Count)
                    throw new InvalidDataException("Folder FirstFolder index is out of range.");

                if(currentRecord.LastFolder < currentRecord.FirstFolder || currentRecord.LastFolder > folderList.Count)
                    throw new InvalidDataException("Folder LastFolder index is out of range.");

                if(currentRecord.FirstFile > fileList.Count)
                    throw new InvalidDataException("Folder FirstFile index is out of range.");

                if(currentRecord.LastFile < currentRecord.FirstFile || currentRecord.LastFile > fileList.Count)
                    throw new InvalidDataException("Folder LastFile index is out of range.");

                int nameStart = (int)(currentRecord.NameOffset + nameListOffset);

                if(nameStart >= toc.Length)
                    throw new InvalidDataException("TOC name read after toc.");

                string folderName = ParserUtils.ReadDynamicString(toc[nameStart..]);

                SgaFolder? currentFolder = null;
                if (!isRoot)
                {
                    currentFolder = new SgaFolder(folderName, newDrive, parent);
                    
                    if(parent == null)
                        newDrive._entries.Add(folderName, currentFolder);
                    else
                        parent._entries.Add(folderName, currentFolder);
                }

                // Loop through the sub folder of this folder and add it to the queue
                for (ushort i = currentRecord.FirstFolder; i < currentRecord.LastFolder; i++)
                {
                    stack.Enqueue(new(folderList[i], currentFolder, false));
                }

                // Loop through the files in this folder and create them.
                for (ushort i = currentRecord.FirstFile; i < currentRecord.LastFile; i++)
                {
                    FileRecord fileRecord = fileList[i];

                    int fileNameOffset = (int)(nameListOffset + fileRecord.NameOffset);

                    if(fileNameOffset >= toc.Length)
                        throw new InvalidDataException("TOC name read after toc.");

                    string fileName = ParserUtils.ReadDynamicString(toc[fileNameOffset..]);

                    // If compressed size + Data offset is bigger then the file size throw exception because there is something wrong.
                    if(fileRecord.RawDataOffset + fileRecord.CompressedSize > sgaStream.Length)
                        throw new InvalidDataException("File data offset or size is invalid.");

                    DateTimeOffset modifiedDate = DateTimeOffset.FromUnixTimeSeconds((long)fileRecord.Modified!);

                    V4FileMetadata metadata = ReadFileMetadata(fileRecord, fileName, sgaStream);

                    SgaFile currentFile = new SgaFile(fileName,
                                                      fileRecord.StorageType,
                                                      fileRecord.RawDataOffset,
                                                      fileRecord.CompressedSize,
                                                      fileRecord.Size,
                                                      modifiedDate,
                                                      metadata.CRC,
                                                      newDrive,
                                                      currentFolder);
                    if(currentFolder == null)
                        newDrive._entries.Add(fileName, currentFile);
                    else
                        currentFolder._entries.Add(fileName, currentFile);
                }
            }
        }
    }

    public void Write(SgaArchive archive, Stream sgaStream)
    {
        List<DriveRecord> driveList = new List<DriveRecord>();
        List<FolderWriterRecord> folderList = new List<FolderWriterRecord>();
        List<SgaFile> fileList = new List<SgaFile>();

        // Traverse drives and append their folder trees
        foreach (var drive in archive.Drives)
        {
            var stack = new Stack<FolderWriterRecord>();
            ushort firstFolder = (ushort)folderList.Count;
            ushort firstFile = (ushort)fileList.Count;

            FolderWriterRecord folderTest = new FolderWriterRecord(null, drive);
            stack.Push(folderTest);
            folderList.Add(folderTest);

            while (stack.Count > 0)
            {
                var f = stack.Pop();
                f.FirstFolder = (ushort)folderList.Count;
                f.FirstFile = (ushort)fileList.Count;
                
                IReadOnlyCollection<SgaEntry> Contents;
                if(f.Drive != null)
                    Contents = f.Drive.Contents;
                else
                    Contents = f.Folder!.Contents;

                // Add files of this folder (collect now but add their names later)
                foreach (var e in Contents)
                {
                    if (e is SgaFile sf)
                    {
                        // record file will be appended to fileList, but we also need to keep mapping for names
                        fileList.Add(sf);
                    }

                    if (e is SgaFolder childFolder)
                    {
                        FolderWriterRecord child = new FolderWriterRecord(childFolder, null);
                        folderList.Add(child);
                    }
                }

                for(int i = folderList.Count-1; i >= f.FirstFolder; i--)
                    stack.Push(folderList[i]);

                f.LastFolder = (ushort)folderList.Count;
                f.LastFile = (ushort)fileList.Count;
                
            }
            driveList.Add(new DriveRecord(drive.Alias, drive.Name, firstFolder, (ushort)folderList.Count, firstFile ,(ushort)fileList.Count, 0));
        }
        
        using var nameBuffer = new MemoryStream();
        
        uint folderOffset = (uint)(TOC_HEADER_SIZE + driveList.Count * DRIVE_SIZE);
        uint fileOffset = folderOffset + (uint)folderList.Count * FOLDER_SIZE;
        uint nameOffset = fileOffset + (uint)fileList.Count * FILE_SIZE;

        // Create TOC buffer
        Span<byte> toc = stackalloc byte[(int)nameOffset];

        // Write TOC Header
        BinaryPrimitives.WriteUInt32LittleEndian(toc[..4],    TOC_HEADER_SIZE);           // Drive offset
        BinaryPrimitives.WriteUInt16LittleEndian(toc[4..6],   (ushort)driveList.Count);   // Drive count
        BinaryPrimitives.WriteUInt32LittleEndian(toc[6..10],  folderOffset);              // Folder offset
        BinaryPrimitives.WriteUInt16LittleEndian(toc[10..12], (ushort)folderList.Count);  // Folder count
        BinaryPrimitives.WriteUInt32LittleEndian(toc[12..16], fileOffset);                // File offset
        BinaryPrimitives.WriteUInt16LittleEndian(toc[16..18], (ushort)fileList.Count);    // File count
        BinaryPrimitives.WriteUInt32LittleEndian(toc[18..22], nameOffset);                // Name offset
        BinaryPrimitives.WriteUInt16LittleEndian(toc[22..24], (ushort)(folderList.Count + fileList.Count)); // Name count

        int tocOffset = TOC_HEADER_SIZE;

        // Write drives
        foreach (var drive in driveList)
        {
            System.Text.Encoding.UTF8.GetBytes(drive.DriveAlias, toc[tocOffset..(tocOffset + 64)]);
            System.Text.Encoding.UTF8.GetBytes(drive.DriveName, toc[(tocOffset + 64)..(tocOffset + 128)]);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 128)..(tocOffset + 130)], drive.FirstFolder);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 130)..(tocOffset + 132)], drive.LastFolder);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 132)..(tocOffset + 134)], drive.FirstFile);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 134)..(tocOffset + 136)], drive.LastFile);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 136)..(tocOffset + 138)], drive.FirstFolder);

            tocOffset += DRIVE_SIZE;
        }

        // Write folders
        foreach (var f in folderList)
        {
            uint folderNameOffset = (uint)nameBuffer.Position;
            ParserUtils.WriteDynamicString(nameBuffer, f.Folder != null ? f.Folder.Path : "");

            BinaryPrimitives.WriteUInt32LittleEndian(toc[tocOffset..(tocOffset + 4)],   folderNameOffset);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 4)..(tocOffset + 6)],f.FirstFolder);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 6)..(tocOffset + 8)], f.LastFolder);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 8)..(tocOffset + 10)], f.FirstFile);
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 10)..(tocOffset + 12)], f.LastFile);

            tocOffset += FOLDER_SIZE;
        }

        uint dataOffset = 0; // Set data offset counter to 0.
        // If resulting archive will contain file metadata add the offset for the first file metadata
        if(_metadataState != MetadataState.Missing)
            dataOffset = FILE_METADATA_SIZE;
        
        // Write Files
        foreach (var f in fileList)
        {
            uint folderNameOffset = (uint)nameBuffer.Position;
            ParserUtils.WriteDynamicString(nameBuffer, f.Name);

            BinaryPrimitives.WriteUInt32LittleEndian(toc[tocOffset..(tocOffset + 4)], folderNameOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 4)..(tocOffset + 8)], dataOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 8)..(tocOffset + 12)], f.CompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 12)..(tocOffset + 16)], f.Size);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 16)..(tocOffset + 20)], ParserUtils.ConvertToSgaTimestamp(f.Modified));
            BinaryPrimitives.WriteUInt16LittleEndian(toc[(tocOffset + 20)..(tocOffset + 22)], ParserUtils.WriteStorageType(f.StorageType));

            tocOffset += FILE_SIZE;

            // If new archive file will contain metadata add their size as well, else only add the file size.
            if(_metadataState != MetadataState.Missing)
                dataOffset += f.CompressedSize + FILE_METADATA_SIZE;
            else
                dataOffset += f.CompressedSize;
        }

        uint tocSize = (uint)nameBuffer.Length + nameOffset;

        // Calculate toc hash
        nameBuffer.Seek(0, SeekOrigin.Begin);

        using var tocHash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        tocHash.AppendData("DFC9AF62-FC1B-4180-BC27-11CCE87D3EFF"u8);

        tocHash.AppendData(toc);
        tocHash.AppendData(nameBuffer.ToArray());

        // Create file header:
        Span<byte> fileHeader = stackalloc byte[FILE_HEADER_SIZE];

        "_ARCHIVE"u8.CopyTo(fileHeader);                                                    // Magic word
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[8..12], (uint)archive.Version); // SGA version

        // File hash is skipped, because it does not exist yet.

        System.Text.Encoding.Unicode.GetBytes(archive.ArchiveName, fileHeader[28..156]);                                       // Archive name
        tocHash.GetHashAndReset(fileHeader[156..172]);                                                                         // TOC hash
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[172..176], tocSize);                                               // TOC size
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[176..180], FILE_HEADER_SIZE);                                      // Data Offset
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[180..184], dataOffset - (FILE_METADATA_SIZE - FILE_HEADER_SIZE));  // TOC Offset
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[184..188], I32_PLATFORM);                                          // Platform
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[188..192], 0);                                                     // Unknown 0
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[192..196], ParserUtils.ConvertToSgaTimestamp(archive._timeProvider.GetLocalNow())); // Last modified

        // Setup file hashing function
        using var fileHash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        fileHash.AppendData("E01519D6-2DB7-4640-AF54-0A23319C56C3"u8);

        // Write the file header to the fileStream:
        sgaStream.Write(fileHeader);

        Span<byte> fileMetaData = stackalloc byte[FILE_METADATA_SIZE];
        byte[] buffer = GC.AllocateUninitializedArray<byte>(32 * 1024);

        // Write the actual content of the files.
        foreach(var file in fileList)
        {
            // Do not write file metadata if they were not present in the original file.
            if(_metadataState != MetadataState.Missing)
            {   
                System.Text.Encoding.UTF8.GetBytes(file.Name, fileMetaData[..256]);
                BinaryPrimitives.WriteUInt32LittleEndian(fileMetaData[256..260], file.Crc ?? 0 );

                sgaStream.Write(fileMetaData);
                fileHash.AppendData(fileMetaData);
            }

            ParserUtils.WriteFileContents(file, sgaStream, fileHash, buffer);
        }

        // Write the TOC to both the hash function and the output stream
        sgaStream.Write(toc);
        fileHash.AppendData(toc);
        nameBuffer.CopyTo(sgaStream);
        fileHash.AppendData(nameBuffer.ToArray());
        
        // Write the file hash
        sgaStream.Position = 12;
        sgaStream.Write(fileHash.GetHashAndReset());
    }

    /// <summary>
    /// Retrieves file metadata for the specified file.
    /// </summary>
    private V4FileMetadata ReadFileMetadata(FileRecord file, string headerName, Stream sgaStream)
    {   
        // If whe know that archive does not contain any metadata return empty directly.
        if(_metadataState == MetadataState.Missing)
            return new V4FileMetadata();

        long currentPosition = sgaStream.Position;
        sgaStream.Position = file.RawDataOffset - FILE_METADATA_SIZE;

        // Read file metadata into stack buffer.
        Span<byte> buffer = stackalloc byte[FILE_METADATA_SIZE];
        sgaStream.ReadExactly(buffer);

        // Parser the file metadata into usable data.
        string metaFileName = System.Text.Encoding.UTF8.GetString(buffer[..256]).TrimEnd('\0');
        uint crc = BinaryPrimitives.ReadUInt32LittleEndian(buffer[256..260]);

        sgaStream.Position = currentPosition;

        // If _metadataState is not known test if the metadata are valid. if yes return metadata if not return empty.
        if(_metadataState == null && metaFileName != headerName)
        {
            _metadataState = MetadataState.Missing;
            return new V4FileMetadata();   
        }

        _metadataState = MetadataState.Present;
        return new V4FileMetadata(metaFileName, crc);
    }

    enum MetadataState
    {
        Present,
        Missing
    }
}
