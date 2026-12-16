# SGA V4

## Archive Header

| Start | Stop | Size  | Type              | Name         |
| ----- | ---- | ----- | ----------------- | ------------ |
| 0     | 7    | 8     | ASCII             | Magic word   |
| 8     | 9    | 2     | UInt-16           | Version major|
| 10    | 11   | 2     | UInt-16           | Version minor|
| 12    | 27   | 16    | MD5 Hash          | File hash    |
| 28    | 155  | 128   | String (utf-16-le)| Archive name |
| 156   | 171  | 16    | MD5 Hash          | TOC hash     |
| 172   | 175  | 4     | UInt-32           | TOC size     |
| 176   | 179  | 4     | UInt-32           | Data offset  |
| 180   | 183  | 4     | UInt-32           | Platform     |

1. Magic word - Used to identify a file as an SGA archive. Always contains an ASCII string with the value "ARCHIVE_".
2. Version Major - Used to identify the exact version of sga archive. For SGA V4, it should always be 4.
3. Version Minor - Sometimes called product. Identify the subversion of the archive.

> For Company of Heroes the version is always 4.0. From my research there is also archive version 4.1 which belongs to sga archives for [Company of Heroes Online](https://companyofheroes.fandom.com/wiki/Company_of_Heroes:_Online). But i was not able to get Company of Heroes Online or any of its archives, so i was not able to verify this. Source: [Tools for extracting Company of Heroes 3 (Pre-alpha)](https://janne252.dev/content/2021/coh3-pre-alpha-extract-sga#history)

3. File hash - Used for [error correction](./Error-Correction.md).
4. Archive name - UTF-16-LE string with the name of the archive. This name does not need to be the same as the name of the file itself.
5. TOC hash - Used for [error correction](./Error-Correction.md).
6. TOC size - Table of contents size in bytes.
7. Data offset - The starting position of the data block.
8. Platform - Defines the platform for which an archive was packed for. There are 2 possible options:
    - **1** - Intel X86 - Used in archives for PC games. The archive is formatted in Little-endian.
    - **2** - [Xenon32](https://en.wikipedia.org/wiki/Xenon_(processor)) - Used in archives for Xbox 360 games. The archive is formatted in Big-endian.

> There is probably no sga v4 archive with platform set to anything different then 1, but SGA V3 for The Outfit which is a Xbox 360 game has platform set to 2 and archive.exe for both Company of Heroes and Company of Heroes 2 can pack Xenon32 archives.

> Open Compote only supports working with platform 1 Little-endian archives.

## Table of Contents (TOC)
The table of contents is located directly after the archive header. TOC is divided into 5 parts: TOC header, Drive definition list, Folder definition list, File definition list and name list.

### TOC Header

| Start | Stop | Size  | Type              | Name         |
| ----- | ---- | ----- | ----------------- | ------------ |
| 0     | 3    | 4     | UInt-32           | Drive offset |
| 4     | 5    | 2     | UInt-16           | Drive count  |
| 6     | 9    | 4     | UInt-32           | Folder offset|
| 10    | 11   | 2     | UInt-16           | Folder count |
| 12    | 15   | 4     | UInt-32           | File offset  |
| 16    | 17   | 2     | UInt-16           | File count   |
| 18    | 21   | 4     | UInt-32           | Name offset  |
| 22    | 23   | 2     | UInt-16           | Name count   |

1. Drive offset - Relative offset to start of the drive definition list. (Always 24)
2. Drive count - Count of drives(Root folders) in the archive.
3. Folder offset - Relative offset to start of the folder's definition list.
4. Folder count - Count of folders in the archive.
5. File offset - Relative offset to the start of the file definitions list.
6. File count - Count of files in archives.
7. Name offset - Relative offset to the start of the name array.
8. Name count - Count of names in the archive.

Offsets represent the count of bytes from the start of the TOC header. (Toc starts after the data offset field, at position 180.)

### Drives definition

| Start | Stop | Size  | Type              | Name         |
| ----- | ---- | ----- | ----------------- | ------------ |
| 0     | 63   | 64    | String            | Alias        |
| 64    | 127  | 64    | String            | Name         |
| 128   | 129  | 2     | UInt-16           | First folder |
| 130   | 131  | 2     | UInt-16           | Last folder  |
| 132   | 133  | 2     | UInt-16           | First file   |
| 134   | 135  | 2     | UInt-16           | Last file    |
| 136   | 137  | 2     | UInt-16           | Root folder  |

1. Alias - 64 characters long UTF-8 encoded string working as a drive name alias.
2. Name - 64 characters long UTF-8 encoded string representing the name of the drive.

> I'm not sure what the difference is between the Name and Alias fields. Some archives have these values the same, some have different values.

3. First folder - Index into the folder definition list to the first folder in the drive.
4. Last folder - Index into the folder definition list to the last folder in the drive.
5. First file - Index into the file definition list to the first file in the drive.
6. Last file - Index into the file definition list to the last file in the drive.
7. Root folder - Index into the folder definition of this drive root folder.

>  File and folder definitions are indexed from 0. The root folder is generally the first folder in the folder list. The last file/folder index is the index of the first object that is not present in the folder. If the first and last indexes have the same value, that means the driver or folder does not contain any folders/files.

### Folders definition

| Start | Stop | Size  | Type              | Name         |
| ----- | ---- | ----- | ----------------- | ------------ |
| 0     | 3    | 4     | UInt-32           | Name offset  |
| 4     | 5    | 2     | UInt-16           | First folder |
| 6     | 7    | 2     | UInt-16           | Last folder  |
| 8     | 9    | 2     | UInt-16           | First file   |
| 10    | 11   | 2     | UInt-16           | Last file    |

1. Name offset - Byte offset to the beginning of the name of this folder in the name list.
2. First folder - Index into the folder definition list to the first subfolder in the folder.
3. Last folder - Index into the folder definition list to the last subfolder in the folder.
4. First file - Index into the file definition list to the first file in the folder.
5. Last file - Index into the file definition list to the last file in the folder.

### File definition

| Start | Stop | Size  | Type              | Name              |
| ----- | ---- | ----- | ----------------- | ----------------- |
| 0     | 3    | 4     | UInt-32           | Name offset       |
| 4     | 7    | 4     | UInt-32           | Data Offset       |
| 8     | 11   | 4     | UInt-32           | Compressed Size   |
| 12    | 15   | 4     | UInt-32           | Decompressed Size |
| 16    | 19   | 4     | 32-bit Unix time  | Modified          |
| 20    | 21   | 2     | UInt-16           | Storage type      |

1. Name offset - Byte offset to the beginning of the name of this folder in the name list.
3. Data Offset - Relative byte offset to the beginning of the buffer containing the file data in the data block.
4. Compressed Size - Size of the compressed data in the data block. (bytes)
5. Decompressed Size - Size of the decompressed file. (bytes)
6. Modified - 32-bit Unix timestamp of the time when the file was last changed.
8. Storage type - type of compression used.

#### Storage type:
The storage type flag determines whether the file is compressed and, if so, which compression type was used. It can be one of three values:

- 0 - Uncompress
- 256 - Stream compress
- 512 - Buffer compress

### Name list
Name list is an Array of ASCII null-terminated strings representing the names of all files and folders in the archive.

## Data Block
The Data block remains the same between all SGA versions. For more info, see [Data block](index.md#data-block).

### File Metadata
File metadata is a block of information about a file directly **before** the file contents of a file. It is 260 bytes long and contains the name of the file and his crc.

| Start | Stop | Size  | Type              | Name              |
| ----- | ---- | ----- | ----------------- | ----------------- |
| 0     | 255  | 256   | String (UTF-8)    | File name         |
| 256   | 260  | 4     | UInt-32           | CRC               |

1. File name - Name of the file. Same as the name from the Name list for this file. 
3. CRC - CRC-32 hash, calculated from the uncompressed file contents.

> From my research, the file metadata function similarly to [file metadata](./SGA-V2.md) in sga V2 for Dawn of war. So they are not required by the games it self, but, they can be used by mod tools, in this case to contain the CRC of the specific file. As you might noticed the Modified was moved in this version to the toc file definition and in V7 the crc was also moved to the toc file header and the entire metadata block has ben removed.