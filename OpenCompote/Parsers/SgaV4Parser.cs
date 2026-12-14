using System.Buffers.Binary;
using System.Security.Cryptography;
using OpenCompote.SGA.Parsers.Structs;

namespace OpenCompote.SGA.Parsers;

internal class SgaV4Parser : ISgaParser
{
    // Archive record sizes
    private const int FILE_HEADER_SIZE = 184;
    private const int TOC_HEADER_SIZE = 24;
    private const int DRIVE_SIZE = 138;
    private const int FOLDER_SIZE = 12;
    private const int FILE_SIZE = 22;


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
        uint platform = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader[180..184]);

        byte[]? generatedFileHash = ParserUtils.HashMD5(sgaStream, sgaStream.Length-sgaStream.Position, "E01519D6-2DB7-4640-AF54-0A23319C56C3"u8);
        if(generatedFileHash == null || !fileHash.SequenceEqual(generatedFileHash))
            throw new InvalidDataException("File hash invalid.");
        
        // Read toc
        Span<byte> toc = stackalloc byte[(int)tocSize];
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
        
        if(dataOffset != sgaStream.Position)
            throw new InvalidDataException("Data offset invalid.");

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

        int tocOffset = TOC_HEADER_SIZE;

        // Read drive definitions
        for (int i = 0; i < driveCount; i++)
        {
            DriveRecord internalDrive = new DriveRecord(
                System.Text.Encoding.UTF8.GetString(toc[tocOffset..(tocOffset + 64)]).TrimEnd('\0'),
                System.Text.Encoding.UTF8.GetString(toc[(tocOffset + 64)..(tocOffset + 128)]).TrimEnd('\0'),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 128)..(tocOffset + 130)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 130)..(tocOffset + 132)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 132)..(tocOffset + 134)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 134)..(tocOffset + 136)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 136)..(tocOffset + 138)])
            );

            driveList.Add(internalDrive);
            tocOffset += DRIVE_SIZE;
        }

        // Read folder definitions
        for (int i = 0; i < folderCount; i++)
        {
            FolderRecord folder = new FolderRecord(
                BinaryPrimitives.ReadUInt32LittleEndian(toc[tocOffset..(tocOffset + 4)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 4)..(tocOffset + 6)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 6)..(tocOffset + 8)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 8)..(tocOffset + 10)]),
                BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 10)..(tocOffset + 12)])
            );

            folderList.Add(folder);
            tocOffset += FOLDER_SIZE;
        }

        // Read file definitions
        for (int i = 0; i < fileCount; i++)
        {
            uint nameOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[tocOffset..(tocOffset + 4)]);
            uint rawDataOffset = BinaryPrimitives.ReadUInt32LittleEndian(toc[(tocOffset + 4)..(tocOffset + 8)]);
            uint compressSize = BinaryPrimitives.ReadUInt32LittleEndian(toc[(tocOffset + 8)..(tocOffset + 12)]);
            uint decompressSize = BinaryPrimitives.ReadUInt32LittleEndian(toc[(tocOffset + 12)..(tocOffset + 16)]);
            uint modified = BinaryPrimitives.ReadUInt32LittleEndian(toc[(tocOffset + 16)..(tocOffset + 20)]);
            ushort storageType = BinaryPrimitives.ReadUInt16LittleEndian(toc[(tocOffset + 20)..(tocOffset + 22)]);

            Console.WriteLine(ParserUtils.ParseStorageType(storageType));

            var file = new FileRecord(nameOffset, ParserUtils.ParseStorageType(storageType), rawDataOffset + dataOffset, compressSize, decompressSize, modified);
            fileList.Add(file);
            tocOffset += FILE_SIZE; // only add the 3 last reads to the offset;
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

                    SgaFile currentFile = new SgaFile(fileName,
                                                      fileRecord.StorageType,
                                                      fileRecord.RawDataOffset,
                                                      fileRecord.CompressedSize,
                                                      fileRecord.Size,
                                                      modifiedDate,
                                                      null,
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
        throw new NotImplementedException();
    }
}