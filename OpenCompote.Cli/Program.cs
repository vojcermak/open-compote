// See https://aka.ms/new-console-template for more information
using OpenCompote.SGA;

/*
- Pack archive
- Unpack archive
- List
- Get specific file/folder/drive
- Add specific file/folder/drive
- remove specific file/folder/drive
*/

if (args.Length == 0)
{
    Console.WriteLine("Usage: dotnet run -- <path-to-sga-file> [extract-folder]");
    return;
}

string sgaPath = args[0];

string? outDest = null;
if(args.Length >= 2)
    outDest = args[1];


// Console.WriteLine("Writing {0}", sgaPath);
// using (SgaArchive archive = SgaArchiveFile.Create(sgaPath, SgaVersion.V5, true))
// {
//     if(outDest != null)
//         archive.ImportDriveFromDirectory(outDest, StorageType.StreamCompress);
// }

Console.WriteLine("Reading {0}", sgaPath);
using (SgaArchive archive = SgaArchiveFile.Open(sgaPath, SgaMode.Read))
{
    Console.WriteLine("Archive name: {0}",archive.ArchiveName);
    Console.WriteLine("Last modified: {0}",archive.LastModified?.ToLocalTime());
    Console.WriteLine("Block size: {0}",archive.BlockSize);
    Console.WriteLine("Drives:");

    foreach (var drive in archive.Drives)
    {
        Console.WriteLine("    Drive name: {0}", drive.Name);
        Console.WriteLine("    Drive alias: {0}", drive.Alias);

        Stack<Tuple<SgaEntry, int>> stack = new Stack<Tuple<SgaEntry, int>>();

        foreach(var item in drive.Contents)
            stack.Push(new Tuple<SgaEntry, int>(item,0));

        while(stack.Count > 0)
        {
            var item = stack.Pop();
            SgaEntry entry = item.Item1;

            if (entry is SgaFile file)
            {
                Console.WriteLine(new string(' ', item.Item2 *2) + $"    File: {file.Name} - Type: {file.StorageType} - Verification: {file.VerificationType} - Size: {file.Size} - Modified: {file.Modified?.ToLocalTime()} - CRC: {file.Crc:X8}");
                Console.WriteLine(new string(' ', item.Item2 *2) + $"    Validation result: {file.Validate()}");
                // if dump folder is specified export all files to there.
            }
            else if (entry is SgaFolder folder)
            {
                Console.WriteLine(new string(' ', item.Item2 *2) + $"    Folder: {folder.Name}");
                // Push subentries onto the stack
                foreach(var subEntry in folder.Contents.Reverse())
                {
                    stack.Push(new Tuple<SgaEntry, int>(subEntry, item.Item2 + 1));
                }
            }
        }
    }

    if(outDest != null)
        archive.ExtractToDirectory(outDest);
}
