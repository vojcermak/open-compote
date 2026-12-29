namespace OpenCompote.SGA.Parsers.Structs;

internal readonly struct V7FolderRecord(
  uint nameOffset,
  uint firstFolder,
  uint lastFolder,
  uint firstFile,
  uint lastFile)
{
    public uint NameOffset { get; } = nameOffset;
    public uint FirstFolder { get; } = firstFolder;
    public uint LastFolder { get; } = lastFolder;
    public uint FirstFile { get; } = firstFile;
    public uint LastFile { get; } = lastFile;
}
