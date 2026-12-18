# Format Schema

This page contains documentation for the open-compote libraries and schema documentation for all supported formats and versions. Currently, only `.sga` versions 2, 4, 5 and 7 have documented schema. But I would like to add support for all `.sga` versions and other Relic formats in the future.

# SGA Archive
Relic game archive is a binary file format. It is used for storing compressed folder structures similar to ZIP or RAR formats. SGA format is developed by Relic Entertainment for their Essence game engine. Can be identified by the .sga file extension.

SGA folder structure is similar to the Windows file system. The structure is divided into drives, folders, and files. A drive functions as the root object of the folder structure, similarly to Windows drives (`C:\`, `D:\`, ...). SGA drives can contain files directly and can also contain folders. Each folder can contain files and other subfolders.

List of Essence engine games and associated .sga versions:

<div style="max-width: 600px;">

| Version        | Games                                                          |
| --------       | -------------                                                  |
| [2.0](SGA-V2.md)| Impossible Creatures,<br> Warhammer 40,000: Dawn of War|
| 3.0            | The Outfit                                                     |
| [4.0](SGA-V4.md)| Company of heroes                                      |
| [5.0](SGA-V5.md)| Warhammer 40,000: Dawn of War 2                        |
| 6.0            | Can be created using Company of Heroes 2 archive.exe.          |
| [7.0](SGA-V7.md)| Company of Heroes 2                                    |
| 9.0            | Warhammer 40,000: Dawn of War 3                                |
| 10.0           | Age of Empires 4,<br> Company of Heroes 3                      |

</div>

> SGA archives used by Impossible Creatures and Warhammer 40,000: Dawn of War are both marked as version 2, but both formats are incompatible with each other. More info in [2.0](SGA-V2.md#file-definition).

## SGA file structure overview 
SGA archive is divided into three main parts: Archive header, Table of contents and Data block. Position, size and exact fields of all parts are different between versions.

### SGA Archive header
It is always at the beginning of the file. It starts with the ASCII string "_ARCHIVE", followed by the version field and other global information about the archive, such as its size or checksum.

### Table of contents (TOC)
The table of contents always contains metadata about files and folders in the archive, like their names, structure and sizes. It is usually positioned directly after the archive header, but in some versions(v5.0) of SGA format can also be positioned at the end of the file.

### Data block
The data block contains the content of the archived files. Contents of each file is stored one after another, in some versions there is an optional metadata block containing more information about the file before each file content. Each entry is either raw or ZLIB-compressed according to its Storage type defined in TOC.

The archive header's Data offset field is the absolute file position at which the data block begins. The Data offset stored in each TOC file definition is relative to that position and points to the beginning of the file content.

In SGA versions 2 and 4, there is an optional metadata block located immediately before each file content. The Data offset of the file always points to the start of the actual content, not to the start of the metadata. The metadata are located directly before the file content. The metadata block contains some additional information about the file, like its Name, CRC or Modification date. These fields are different between each archive version.