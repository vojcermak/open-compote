namespace OpenCompote.SGA.Parsers.Structs;

internal readonly struct V7DriveRecord(
  string driveAlias,
  string driveName,
  uint firstFolder,
  uint lastFolder,
  uint firstFile,
  uint lastFile,
  uint rootFolder)
{
    public string DriveAlias { get; } = driveAlias;
    public string DriveName { get; } = driveName;
    public uint FirstFolder { get; } = firstFolder;
    public uint LastFolder { get; } = lastFolder;
    public uint FirstFile { get; } = firstFile;
    public uint LastFile { get; } = lastFile;
    public uint RootFolder { get; } = rootFolder;
}