# Storage

`src/TernarySim.Storage` holds everything that lives outside the emulated machine: the TFS file system on a disk image, the image files, the bridge to a folder on the real computer, and the SQLite database of the web app. It depends only on `TernarySim.Core` (for `ISectorStore`, `IHostFiles`, `HostError`) and, for the database, `Microsoft.Data.Sqlite`.

| File | Contents |
|---|---|
| `TfsVolume.cs`, `TfsEntry.cs`, `TfsException.cs` | The TFS file system on any `ISectorStore` |
| `SectorImage.cs`, `DiskFile.cs`, `MemoryDisk.cs` | Disks: a file format, a disk that works in place on a file, a disk in memory |
| `TryteFile.cs`, `TryteText.cs` | Converting between trytes and bytes or text |
| `HostFolder.cs` | The shared folder behind the host bridge (`IHostFiles`) |
| `AppDatabase.cs` | The SQLite database |

## Disks

A disk is an `ISectorStore`: `SectorCount`, `ReadSector(n, short[])`, `WriteSector(n, short[])`. A **sector** holds 729 trytes, and a tryte is an `int16` in the computer, so one sector is 1,458 bytes.

| Class | What it is |
|---|---|
| `MemoryDisk` | All sectors in a `short[]`. The default size is 19,683 sectors (3^9), about 28.7 million bytes as a file. `MemoryDisk.Load(path)` reads an image, `Save` writes one. |
| `DiskFile` | Works on the image file in place through `RandomAccess`: nothing is loaded into memory. It opens read-write with `FileShare.Read` (others may read, not write) or read-only with `FileShare.ReadWrite`. Writes go straight to the file; `Dispose` flushes. Linux and macOS do not keep a second writer away by these modes in every case, so a writer there also holds `<image>.lock` beside the image and deletes it at the end. `DiskFile.Create(path, source)` copies a disk into a new file and replaces an older one only when the copy is complete. |
| `SectorImage` | The file format: the sectors one after the other, each as 729 little-endian `int16`, with **no header**. A file is therefore always `sectors × 1,458` bytes; the 19,683-sector disk is 28,697,814 bytes. `SectorImage.Write` writes to a temporary file and then renames it, so a crash never leaves half an image. Values outside ±9,841 are wrapped when an image is loaded. |

### Reading an image by hand

Because the format has no header, a few lines of any language can read one. This is the first sector of a disk formatted with `tern disk format`, read with Python (`struct.unpack('<729h', ...)`); words are two trytes, low tryte first, `word = lo + hi × 19683`:

```text
size 28697814
tryte 9,10: 84 70 TF
word at 11: 1
word at 13: 19683
word at 15: 1
word at 17: 54
word at 19: 298
word at 21: 299
word at 23: 55
word at 25: 0
```

## TFS, the file system

`TfsVolume` implements the file system of `docs/spec/04-os.md` on any `ISectorStore`. TernDOS has its own implementation in C (`os/kernel/tfs.c`); the C# one is used by the tools, the server and the tests, and both read the same disks.

### Layout

One **cluster** is one sector (729 trytes).

| Sectors | Contents |
|---|---|
| 0 | Boot sector. The parameter block starts at tryte 9. |
| 1 to 54 | The FAT: one word per cluster, so one sector holds 364 words and a word may straddle two sectors (54 sectors for 19,683 clusters). |
| 55 to 297 | The kernel: at most 243 sectors (`InstallKernel`). |
| 298 | The root directory (a cluster like any other). |
| 299 onward | Data clusters. |

The parameter block in sector 0 (words, low tryte first), as measured above:

| Tryte | Field | Value |
|---|---|---|
| 9, 10 | signature | `T`, `F` (84, 70) |
| 11 | version | 1 |
| 13 | total sectors | 19,683 |
| 15 | FAT start | 1 |
| 17 | FAT sectors | 54 |
| 19 | root cluster | 298 |
| 21 | data start | 299 |
| 23 | kernel start | 55 |
| 25 | kernel sectors | 0 on an empty disk |
| 27 | kernel load address | |
| 29 | kernel entry address | |
| 31 to 46 | volume label | 16 trytes of ASCII |

A **FAT entry** is a word: 0 free, a cluster number for the next cluster of the file, -1 end of chain, -3 reserved (the boot sector, the FAT itself, the kernel area, the root). On the freshly formatted disk the first two entries read -3 and the entry of the root cluster reads -1.

A **directory entry** is 27 trytes:

| Tryte | Field |
|---|---|
| 0 to 15 | name, 16 trytes, padded with 0 |
| 16 | attributes: a sum of directory 1, read-only 3, hidden 9, system 27 |
| 17 | first cluster (word, two trytes) |
| 19 | size in trytes (word) |
| 21 | date, `YYYYMMDD` as a number |
| 23 | time, `HHMMSS` as a number |

The first tryte of the name is 0 at the end of the directory and -1 for a deleted entry. Valid name characters are ASCII letters and digits and `_ - . ~ ! # $ % & ( ) @ ^ { }`, at most 16; names compare without regard to case and are stored as written.

### Operations (`TfsVolume`)

`Format(store, label)`, `Open(store)`, `List`, `Exists`, `ReadFile`, `ReadText`, `WriteFile`, `WriteText`, `MakeDirectory`, `Delete`, `Rename`, `SetAttributes`, `InstallBoot`, `InstallKernel`, `Check`, and `FreeSectors`. Paths look like `C:\BIN\ASM.EXE` or `\BIN\ASM.EXE`.

`WriteFile` writes the data clusters first, then the directory entry, then frees the old chain. A crash in the middle therefore leaves either the old file or the new one, and at worst some lost clusters, which `Check` reports. A new content that would only fit into the clusters of the old one is refused with -6, unless the caller passes `overOld: true` (the server does when it updates its copy of the disk in memory).

`Check()` returns a list of problems: reserved clusters in use, chains with loops, clusters shared by two files (cross-links), clusters in use that no file owns (lost), and a size that does not match the length of the chain. `tern disk check` prints it, or `No problems found.`

Errors are `TfsException` with a code that is also the return value of the system calls: -1 failed, -2 not found, -3 already exists, -5 denied, -6 disk full, -7 not a directory, -8 is a directory, -13 bad argument, -14 not empty.

## Files, text and programs

Disks, the host folder and the command line all convert between trytes and bytes in the same way (`TryteFile.cs`, `TryteText.cs`):

| Kind | Chosen by | On the real computer | In trytes |
|---|---|---|---|
| Text | default | UTF-8, any line ends | one Unicode code point per tryte. CR LF becomes LF, a byte-order mark is dropped, code points above 9,841 become `?`, a surrogate pair becomes one tryte. On the way back, LF stays LF; only a text on drive H that had CR LF at the end of its first line gets CR LF again. |
| Program | the extension `.EXE` | two bytes per tryte, little-endian | exact |
| Binary | the extensions `.BIN .DAT .BMP .PNG .WAV .ZIP .GZ .TAR .JPG .GIF .PDF`, or an explicit option | one byte per tryte | 0 to 255 |

`tern disk get/put` and the server's `/api/file` use these rules. The server refuses characters above 9,841 instead of replacing them, and sends a file that does not fit its kind as `.TRB`. See [command-line.md](command-line.md) and [server.md](server.md).

## Host folder bridge

`HostFolder` implements `IHostFiles` for the host bridge device ([devices.md](devices.md#host-bridge-base-63)): a TernDOS program opens `H:\NOTE.TXT` and the bridge opens `NOTE.TXT` inside **one folder** on the real computer. The server uses `data/share` for it (or the folder given to `tern run --share`).

### Safety rules

All of these are enforced in `HostFolder` and covered by `tests/TernarySim.Storage.Tests/HostFolderTests.cs` (the whole Storage test project passed when this was written: 107 tests):

| Rule | What happens |
|---|---|
| Confined to the root | A path is split into names, each name is checked, and the path is rebuilt from the checked names under the root. A leading `\` or `/` means the root of the share, not of the host. `..` that would leave the root is refused (`Paths_cannot_leave_the_folder`). A final containment check on the full path runs as well. |
| No drive or UNC paths | A path that begins with `\\` (UNC) or contains `:` is refused. |
| Bad names | Names with control characters or any of `: < > " \| ? *`, names that end in a dot or a space, and the Windows device names `CON PRN AUX NUL CONIN$ CONOUT$ CLOCK$ COM0-9 LPT0-9` (including the superscript digit forms) are refused. |
| Links | Symbolic links, junctions and any reparse point are refused and are not listed (`Links_are_refused_and_not_listed`). |
| Handles | At most 81 open files at once. A handle that was closed or never opened gives `BadHandle` (-4). |
| Deleting | The bridge does not delete directories with `Delete` (denied), and `RemoveDirectory` is not recursive. A read-only file cannot be deleted (`Read_only_files_cannot_be_deleted`), and `Replace` does not put another one in its place. |
| Names TFS cannot hold | A host name that TFS does not allow (too long, unusual characters) is listed under a short alias: `long file name.txt` becomes `long_~ckdjg3.txt`, which can be used to open it. The digits come from the full name alone, so an alias never moves to another file; one that fits two files is refused (`HostAliasTests.cs`). |
| Names Windows reads differently | A host name that ends in a space, and Windows' own short names (`REPORT~1.TXT`), are refused, because Windows would open another file (`HostFolderBorderTests.cs`). |
| Upper and lower case | TernDOS does not tell `note.txt` from `NOTE.TXT`, Linux does. There the bridge looks for a name in any spelling; when two files differ only in that, it refuses both rather than guess (`SpellingOf`). A new file gets the name as the program wrote it. |
| Links put in after the check | An opened file is refused when it really lies outside of the folder (`OpenedFile.cs`). While something is created, deleted, renamed, replaced or gets attributes, all folders on the way are held open, so that nobody can move them away and put a link in their place (`HeldFolders.cs`). Linux and macOS cannot hold a folder like that; there each folder on the way is only looked at once more right before, so a short moment remains. One way remains, for a program on the computer itself: it can empty such a folder and turn it into a link in that moment. Listing goes by the path only, and a hard link looks like any other file. |
| Size on the disk | Programs can make the folder grow by 1 GB until the bridge starts again (what they delete or replace counts back once it is really gone, so replacing a file needs room for both for a moment; what you put in does not count), and 512 MB of the drive stay free. Then they get `DiskFull` (-6), and commands say `The disk is full`, as on drive C:. The numbers are in `HostLimits.cs`. |
| Size in memory | An open text file is held in memory, so all of them together have at most 64 million characters. Beyond that opening or writing fails (-1). |
| Seeks | A seek past the end stops at the end. |
| Errors | `IOException` and `ArgumentException` become `Failed` (-1), `UnauthorizedAccessException` becomes `Denied` (-5), a full disk `DiskFull` (-6). |

Three kinds of open file exist, by name as above: `ProgramFile` (`.EXE`), `BinaryFile` and `TextFile`. A text file is held in memory as trytes and is **saved on close if it changed**; `Dispose` and `CloseAll` save open ones too (`Disposing_saves_open_text_files`), but not one that was replacing an old file: there the old file stays. A text file opened for read-write but not changed is not rewritten (`Reading_a_text_file_through_mode_2_does_not_rewrite_it`). The size of a text file reported by `Stat` is the size in **host bytes**, not trytes.

**Replacing a file** goes through `FileReplacement.cs`: the new content is written to `SAVE????????.$$$` in the same folder, brought to the disk, and moved over the old file in one step. The bridge uses it for every file that is opened to be written anew and for every changed text; the server uses it for uploads and for programs compiled in the page. The old file is held open meanwhile, so nobody else changes it. The name keeps the spelling it had. Tests: `HostFolderSaveTests.cs`, and `SaveOnHostTests.cs` for the programs of TernDOS.

Everything the server adds to this is listed in [server.md](server.md): the shared folder is created inside the data folder, a watcher tells browsers when files change, and file uploads and downloads through the REST API go through `FileStore`, which holds the folders in the same way.

## The SQLite database

`AppDatabase` keeps the web app's data in one file with `Microsoft.Data.Sqlite`. It opens a connection per call from the pool, runs in WAL mode (`PRAGMA journal_mode = WAL`; the `-wal` and `-shm` files appear beside the database) and keeps its schema version in `PRAGMA user_version`. A list of migrations moves an old database forward; two exist so far. A database written by a **newer** program is refused with `InvalidDataException` rather than damaged.

| Table | Columns | Used for |
|---|---|---|
| `settings` | `key` (primary), `json` | Browser settings, by key; also the Circuit lab under the key `lab/circuits`, and under `clock` the setting and the battery of the clock chip U23. REST: `/api/settings/{key}`, `/api/lab`. |
| `progress` | `lesson` (primary), `json` | Lesson progress. REST: `/api/progress`. |
| `snapshots` | `id`, `name`, `note`, `created` (milliseconds), `preview_text`, `preview_png`, `size`, `data` | Machine snapshots (the packed bytes of [fast-engine.md](fast-engine.md#snapshots)). REST: `/api/snapshots`. |
| `diagnostics` | `id`, `time`, `kind`, `json` | Error reports from the browser. REST: `POST /api/diagnostics`. Capped at the newest 5,000 (`MaxDiagnostics`). |

The first version of the schema also made `layouts`, `circuits`, `debug_state` and `bench`, which nothing ever used. The second migration drops each of them that is empty; one with something in it stays.

## Where things are on the computer

For the server, everything is below the data folder (`--data`, default `data/` at the root of the repository). The tree below is what a first start made. Measured, with `--data artifacts/simdocs/serverdata`:

```text
<data folder>/
  disk.tfs             28,697,814 bytes   drive C: (a TFS image, 19,683 sectors)
  system/
    rom.bin            the ROM, as 2 bytes per tryte
    rom.sym            symbols of the ROM (BIOS)
    kernel.sym         symbols of the kernel
    symbols/           symbols of COMMAND and of the programs in \BIN, NAME-<hash of the program>.sym
    files.txt          the files that the system has put on drive C, with a hash of each
    stamp.txt          hash of the system sources and tools that built the above
  share/               drive H: (the shared folder; README.TXT is written on first start)
  ternarysim.db        the SQLite database
  ternarysim.db-shm    SQLite shared memory (while running)
  ternarysim.db-wal    SQLite write-ahead log (while running)
  logs/                ternarysim-YYYYMMDD.log, created when something is logged; at most 7 kept
```

`logs/` did not exist after a normal session: the server logs only warnings and errors (a failed save of drive C:, a machine-thread exception, a system that could not be built) and the sink creates the file on the first line.

The command-line tool (`tern build`) writes `disk.tfs`, `rom.trytes`, `kernel.sym`, `rom.sym` and the folder `symbols` to the folder you give it (default `artifacts/system`). Note the different ROM file name: the server stores its ROM as `system/rom.bin`, `tern` as `rom.trytes` beside the disk. Both hold the same format (`TryteFile`: two bytes per tryte).

### How the server keeps drive C: current

The `os/` folder is the source of the system. At start the server (`src/TernarySim.Server/Machine/SystemSetup.cs`) computes a *stamp*: a hash over every file under `os/` and over the identity of the tools that turn it into a system (`SystemBuilder`, the assembler, `TfsVolume`, `T3`, the instruction set). If the stamp equals `system/stamp.txt` and the ROM and the disk exist, nothing is built. Otherwise it builds the system and **updates the existing disk instead of replacing it**: the boot sector (keeping the volume label) and the kernel sectors are copied, the system folders `C:\LIB`, `C:\BIN`, `C:\SAMPLES` and `C:\HELP` are brought up to date file by file, and in the root only `COMMAND.*`. Everything else in the root stays. If the existing disk cannot be read as TFS it is renamed `disk.tfs.damaged-<date>-<time>` and a fresh one is written. The stamp is written only when the build had no errors, so a broken `os/` is retried at every start and the last good system keeps running.

What happens to a file in a system folder depends on `files.txt`, the record of what the last setup has put there:

| The file on drive C | What the update does |
|---|---|
| is as the last setup left it | replaces it, or deletes it when the new system does not have it any more |
| was changed by you, or is yours | leaves it alone. When the new system has a file of the same name, a notice names yours |
| is missing | writes it again |

A disk from before 2026-12-26 has no record. There every system file is replaced, as it always was, so a change of yours in one of them is lost at this one update. Two exceptions: your own program in `C:\BIN` stays when the `.SYM` beside it names your source. And of the old files only those are deleted that a system build surely wrote: `.SYM` files beside programs of the system, and QB, which is called TB now. `COMMAND.SYM` stays there; nothing reads it any more, so you can delete it. After you have loaded a backup of drive C, the next update works without a record as well.

If there is not enough room, nothing is changed. The notice says how many trytes must be free, and the system from before goes on working.

The symbols of the shipped programs are not on drive C, because they would take up a third of it. The debugger compares the content of a program with the hash in the name of the symbol file. So a copy with another name still has its names, and your own `CALC.EXE` never gets those of the shipped one. Symbols of older systems are kept for saved moments, 500 files at most.
