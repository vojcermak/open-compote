namespace OpenCompote.SGA.Parsers.Structs;

internal readonly struct DriveRecord(
  string driveAlias,
  string driveName,
  ushort firstFolder,
  ushort lastFolder,
  ushort firstFile,
  ushort lastFile,
  ushort rootFolder)
{
    public string DriveAlias { get; } = driveAlias;
    public string DriveName { get; } = driveName;
    public ushort FirstFolder { get; } = firstFolder;
    public ushort LastFolder { get; } = lastFolder;
    public ushort FirstFile { get; } = firstFile;
    public ushort LastFile { get; } = lastFile;
    public ushort RootFolder { get; } = rootFolder;
}
