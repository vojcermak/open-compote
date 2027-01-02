using System.Buffers.Binary;
using System.IO.Hashing;
using System.Security.Cryptography;
using OpenCompote.SGA.Parsers.Structs;

namespace OpenCompote.SGA.Parsers;

internal class SgaV7Parser : ISgaParser
{
    // Archive record sizes
    private const int FILE_HEADER_SIZE = 152;
    private const int TOC_HEADER_SIZE = 40;
    private const int DRIVE_SIZE = 148;
    private const int FOLDER_SIZE = 20;
    private const int FILE_SIZE = 30;

    // Available platform values:
    // Currently only platform 1, aka Intel32 little endian is supported.
    private const int I32_PLATFORM = 1;
    
    // Platform 2, aka Xenon32 big endian is not supported.
    // The value it self is stored as big endian so i need to check it as inverted value.
    // Currently only used to show different exception.
    private const int X32_PLATFORM = 0x02000000;

    public void Parse(SgaArchive archive, Stream sgaStream)
    {
        List<V7DriveRecord> driveList = new List<V7DriveRecord>();
        List<V7FolderRecord> folderList = new List<V7FolderRecord>();
        List<V7FileRecord> fileList = new List<V7FileRecord>();

        sgaStream.Position = 0; // ensure that we are on the start of the file.

        // Read file header
        Span<byte> fileHeader = stackalloc byte[FILE_HEADER_SIZE];
        sgaStream.ReadExactly(fileHeader);

        // Parse file header
        archive._archiveName = System.Text.Encoding.Unicode.GetString(fileHeader[12..140]).TrimEnd('\0');
        uint tocSize = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[140..144]);
        uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[144..148]);
        uint platform = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[148..152]);

        if(platform == X32_PLATFORM)
            throw new NotImplementedException("Archives targeting Xenon-32(X32) platform are not supported.");
        if(platform != I32_PLATFORM)
            throw new InvalidDataException($"Invalid SGA platform value '{platform}'.");

        if(dataOffset != FILE_HEADER_SIZE + 0x100 + tocSize)
            throw new InvalidDataException("Data offset invalid.");

        // Reading TOC
        Span<byte> toc = stackalloc byte[(int)tocSize];
        sgaStream.ReadExactly(toc);

        // Parsing TOC header
        uint driveOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[..4]);
        uint driveCount = BinaryPrimitives.ReadUInt32LittleEndian(toc[4..8]);
        uint folderOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[8..12]);
        uint folderCount = BinaryPrimitives.ReadUInt32LittleEndian(toc[12..16]);
        uint fileOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[16..20]);
        uint fileCount = BinaryPrimitives.ReadUInt32LittleEndian(toc[20..24]);
        uint nameListOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[24..28]);
        uint nameCount = BinaryPrimitives.ReadUInt32LittleEndian(toc[28..32]);
        uint hashOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[32..36]);
        archive._blockSize = BinaryPrimitives.ReadUInt32LittleEndian(toc[36..40]);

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
            V7DriveRecord internalDrive = new V7DriveRecord(
                System.Text.Encoding.UTF8.GetString(toc[currentTocOffset..(currentTocOffset + 64)]).TrimEnd('\0'),
                System.Text.Encoding.UTF8.GetString(toc[(currentTocOffset + 64)..(currentTocOffset + 128)]).TrimEnd('\0'),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 128)..(currentTocOffset + 132)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 132)..(currentTocOffset + 136)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 136)..(currentTocOffset + 140)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 140)..(currentTocOffset + 144)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 144)..(currentTocOffset + 148)])
            );

            driveList.Add(internalDrive);
            currentTocOffset += DRIVE_SIZE;
        }

        // Read folder definitions
        for (int i = 0; i < folderCount; i++)
        {
            V7FolderRecord folder = new V7FolderRecord(
                BinaryPrimitives.ReadUInt32LittleEndian(toc[currentTocOffset..(currentTocOffset + 4)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 4)..(currentTocOffset + 8)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 8)..(currentTocOffset + 12)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 12)..(currentTocOffset + 16)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 16)..(currentTocOffset + 20)])
            );

            folderList.Add(folder);
            currentTocOffset += FOLDER_SIZE;
        }

        // Read file definitions
        for (int i = 0; i < fileCount; i++)
        {
            V7FileRecord file = new V7FileRecord(
                BinaryPrimitives.ReadUInt32LittleEndian(toc[currentTocOffset..(currentTocOffset + 4)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 4)..(currentTocOffset + 8)]) + dataOffset,
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 8)..(currentTocOffset + 12)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 12)..(currentTocOffset + 16)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 16)..(currentTocOffset + 20)]),
                toc[currentTocOffset + 20],
                toc[currentTocOffset + 21],
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 22)..(currentTocOffset + 26)]),
                BinaryPrimitives.ReadUInt32LittleEndian(toc[(currentTocOffset + 26)..(currentTocOffset + 30)])
            );

            fileList.Add(file);
            currentTocOffset += FILE_SIZE;
        }

           // build the archive tree 
        foreach (V7DriveRecord driveRecord in driveList)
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

            Queue<Tuple<V7FolderRecord, SgaFolder?, bool>> stack = new ();
            stack.Enqueue(new (folderList[(int)driveRecord.RootFolder], null, true));

            while(stack.Count > 0)
            {
                var (currentRecord, parent, isRoot) = stack.Dequeue();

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
                for (int i = (int)currentRecord.FirstFolder; i < currentRecord.LastFolder; i++)
                {
                    stack.Enqueue(new(folderList[i], currentFolder, false));
                }

                // Loop through the files in this folder and create them.
                for (int i = (int)currentRecord.FirstFile; i < currentRecord.LastFile; i++)
                {
                    V7FileRecord fileRecord = fileList[i];

                    int fileNameOffset = (int)(nameListOffset + fileRecord.NameOffset);

                    if(fileNameOffset >= toc.Length)
                        throw new InvalidDataException("TOC name read after toc.");

                    string fileName = ParserUtils.ReadDynamicString(toc[fileNameOffset..]);

                    // If compressed size + Data offset is bigger then the file size throw exception because there is something wrong.
                    if(fileRecord.RawDataOffset + fileRecord.CompressedSize > sgaStream.Length)
                        throw new InvalidDataException("File data offset or size is invalid.");

                    DateTimeOffset modifiedDate = DateTimeOffset.FromUnixTimeSeconds(fileRecord.Modified);
                    StorageType storageType = ParserUtils.ParseStorageType(fileRecord.StorageType);
                    VerificationType verificationType = ParserUtils.ParseVerificationType(fileRecord.VerificationType);
                    byte[] hashes = ParserUtils.ReadHashList(toc[(int)hashOffset..],
                                                             verificationType,
                                                             fileRecord.HashOffset,
                                                             fileRecord.CompressedSize,
                                                             (uint)archive._blockSize);

                    SgaFile currentFile = new SgaFile(fileName,
                                                      storageType,
                                                      verificationType,
                                                      fileRecord.RawDataOffset,
                                                      fileRecord.CompressedSize,
                                                      fileRecord.Size,
                                                      modifiedDate,
                                                      fileRecord.CRC,
                                                      hashes,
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

        if(archive._blockSize is null || archive._blockSize == 0)
            throw new InvalidDataException("Archive block size is null or 0.");

        uint blockSize = (uint)archive._blockSize;

        // Create TOC buffer
        Span<byte> toc = stackalloc byte[(int)nameOffset];

        // Write TOC Header
        BinaryPrimitives.WriteUInt32LittleEndian(toc[..4],    TOC_HEADER_SIZE);         // Drive offset
        BinaryPrimitives.WriteUInt32LittleEndian(toc[4..8],   (uint)driveList.Count);   // Drive count
        BinaryPrimitives.WriteUInt32LittleEndian(toc[8..12],  folderOffset);            // Folder offset
        BinaryPrimitives.WriteUInt32LittleEndian(toc[12..16], (uint)folderList.Count);  // Folder count
        BinaryPrimitives.WriteUInt32LittleEndian(toc[16..20], fileOffset);              // File offset
        BinaryPrimitives.WriteUInt32LittleEndian(toc[20..24], (uint)fileList.Count);    // File count
        BinaryPrimitives.WriteUInt32LittleEndian(toc[24..28], nameOffset);              // Name offset
        BinaryPrimitives.WriteUInt32LittleEndian(toc[28..32], (uint)(folderList.Count + fileList.Count)); // Name count
        BinaryPrimitives.WriteUInt32LittleEndian(toc[36..40], blockSize);               // Block size (skipped offset for now)

        int tocOffset = TOC_HEADER_SIZE;

        // Write drives
        foreach (var drive in driveList)
        {
            System.Text.Encoding.UTF8.GetBytes(drive.DriveAlias, toc[tocOffset..(tocOffset + 64)]);
            System.Text.Encoding.UTF8.GetBytes(drive.DriveName, toc[(tocOffset + 64)..(tocOffset + 128)]);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 128)..(tocOffset + 132)], drive.FirstFolder);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 132)..(tocOffset + 136)], drive.LastFolder);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 136)..(tocOffset + 140)], drive.FirstFile);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 140)..(tocOffset + 144)], drive.LastFile);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 144)..(tocOffset + 148)], drive.FirstFolder);

            tocOffset += DRIVE_SIZE;
        }

        // Write folders
        foreach (var f in folderList)
        {
            uint folderNameOffset = (uint)nameBuffer.Position;

            string folderName = "";
            if(f.Folder is not null)
            {
                string fullPath = f.Folder.Path;
                folderName = fullPath[(fullPath.IndexOf(":\\") + 2)..];
            }

            ParserUtils.WriteDynamicString(nameBuffer, folderName);

            BinaryPrimitives.WriteUInt32LittleEndian(toc[tocOffset..(tocOffset + 4)],   folderNameOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 4)..(tocOffset + 8)],f.FirstFolder);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 8)..(tocOffset + 12)], f.LastFolder);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 12)..(tocOffset + 16)], f.FirstFile);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 16)..(tocOffset + 20)], f.LastFile);

            tocOffset += FOLDER_SIZE;
        }

        uint dataOffset = 0; // Set data offset counter to 0.
        uint hashOffset = 0; // Set hash offset counter to 0.
        
        // Write Files
        foreach (var f in fileList)
        {
            uint folderNameOffset = (uint)nameBuffer.Position;
            // If verification type is set to Crc or None the hahs offset should be 0.
            uint finalHashOffset = f.VerificationType <= VerificationType.Crc ? 0 : hashOffset; 

            ParserUtils.WriteDynamicString(nameBuffer, f.Name);

            BinaryPrimitives.WriteUInt32LittleEndian(toc[tocOffset..(tocOffset + 4)], folderNameOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 4)..(tocOffset + 8)], dataOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 8)..(tocOffset + 12)], f.CompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 12)..(tocOffset + 16)], f.Size);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 16)..(tocOffset + 20)], ParserUtils.ConvertToSgaTimestamp(f.Modified));
            toc[tocOffset + 20] = ParserUtils.WriteVerificationType(f.VerificationType ?? VerificationType.None);
            toc[tocOffset + 21] = ParserUtils.WriteStorageTypeByte(f.StorageType);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 22)..(tocOffset + 26)], f.Crc ?? 0);
            BinaryPrimitives.WriteUInt32LittleEndian(toc[(tocOffset + 26)..(tocOffset + 30)], finalHashOffset);

            tocOffset += FILE_SIZE;
            dataOffset += f.CompressedSize;
            uint blockCount = f.CompressedSize / blockSize + (f.CompressedSize % blockSize == 0 ? 0u : 1u);

            switch (f.VerificationType)
            {
                case VerificationType.CrcBlocks:
                    hashOffset += blockCount * 4;
                    break;
                case VerificationType.Md5Blocks:
                    hashOffset += blockCount * 16;
                    break;
                case VerificationType.Sha1Blocks:
                    hashOffset += blockCount * 20;
                    break;
                case VerificationType.None:
                case VerificationType.Crc:
                default:
                    break;
            }
        }

        // Write the missing hash offset to the TOC
        BinaryPrimitives.WriteUInt32LittleEndian(toc[32..36], (uint)nameBuffer.Length + nameOffset);
        
        uint tocSize = (uint)nameBuffer.Length + nameOffset + hashOffset;

        // Create file header:
        Span<byte> fileHeader = stackalloc byte[FILE_HEADER_SIZE];

        "_ARCHIVE"u8.CopyTo(fileHeader);                                                    // Magic word
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[8..12], (uint)archive.Version); // SGA version
        System.Text.Encoding.Unicode.GetBytes(archive.ArchiveName, fileHeader[12..140]);    // Archive name
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[140..144], tocSize);            // TOC size
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[144..148], tocSize + FILE_HEADER_SIZE + 256); // Data Offset
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader[148..152], I32_PLATFORM);       // Platform

        // Write the file header to the fileStream:
        sgaStream.Write(fileHeader);

        // Write the TOC to the file stream.
        sgaStream.Write(toc);
        nameBuffer.Position = 0;
        nameBuffer.CopyTo(sgaStream);
        sgaStream.SetLength(sgaStream.Length + hashOffset + 256); // Add the hash block and signature blocks.
        sgaStream.Seek(0, SeekOrigin.End); // move the stream position to the start of the data block.

        byte[] buffer = GC.AllocateUninitializedArray<byte>(32 * 1024);
        Span<byte> hashBlockBuffer = stackalloc byte[(int)hashOffset];
        int hashBlockPosition = 0;

        // Initialize hashing functions.
        Crc32 crcBlockHash = new Crc32();
        using IncrementalHash md5Hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        using IncrementalHash sha1Hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);

        // Write the actual content of the files.
        foreach(var file in fileList)
        {
            if(file.CompressedSize == 0)
                continue;

            using Stream fileContents = file.GetResultStream();

            while (fileContents.Position < fileContents.Length)
            {
                long blockRemaining = Math.Min(blockSize, fileContents.Length - fileContents.Position);

                while (blockRemaining > 0)
                {
                    int readSize = (int)Math.Min(buffer.Length, blockRemaining);
                    int bytesRead = fileContents.Read(buffer, 0, readSize);
                    if(bytesRead == 0)
                        throw new EndOfStreamException("File content ended before the recorded compressed size.");

                    ReadOnlySpan<byte> data = buffer.AsSpan(0, bytesRead);
                    switch(file.VerificationType)
                    {
                        case VerificationType.CrcBlocks:
                            crcBlockHash.Append(data);
                            break;
                        case VerificationType.Md5Blocks:
                            md5Hash.AppendData(data);
                            break;
                        case VerificationType.Sha1Blocks:
                            sha1Hash.AppendData(data);
                            break;
                    }

                    sgaStream.Write(data);
                    blockRemaining -= bytesRead;
                }

                switch(file.VerificationType)
                {
                    case VerificationType.CrcBlocks:
                        crcBlockHash.GetHashAndReset(hashBlockBuffer.Slice(hashBlockPosition, 4));
                        hashBlockPosition += 4;
                        break;
                    case VerificationType.Md5Blocks:
                        md5Hash.GetHashAndReset(hashBlockBuffer.Slice(hashBlockPosition, 16));
                        hashBlockPosition += 16;
                        break;
                    case VerificationType.Sha1Blocks:
                        sha1Hash.GetHashAndReset(hashBlockBuffer.Slice(hashBlockPosition, 20));
                        hashBlockPosition += 20;
                        break;
                }
            }
        }

        sgaStream.Position = FILE_HEADER_SIZE + nameBuffer.Length + nameOffset; // Seek to the start of the hash block.
        sgaStream.Write(hashBlockBuffer); // Write the hash block buffer.
    }
}
