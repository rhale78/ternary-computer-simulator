using System.Text;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Machine;

public sealed partial class MachineHost
{
    /// <summary>Everything about this moment. Runs on the machine thread; packing it is somebody else's work.</summary>
    internal (MachineSnapshot Snapshot, string Screen) TakeSnapshot(BufferedDisk disk)
    {
        if (!_powered)
        {
            throw new InvalidOperationException("The machine is switched off, so there is nothing to save.");
        }
        if (IsBare)
        {
            throw new InvalidOperationException("The bare machine is on. A moment can be saved after going back to TernDOS.");
        }
        LeaveCircuit();
        SnapshotProgram[] programs = _debug.Images.Where((ProgramImage i) => i.Pid is not null)
            .Select((ProgramImage i) => new SnapshotProgram(i.Pid!.Value, i.Path, i.Base, i.Size)).ToArray();
        SnapshotNotes notes = new SnapshotNotes(
            _debug.Find(DebugInfo.RomId)?.Symbols?.ToText() ?? "", _debug.Find(DebugInfo.KernelId)?.Symbols?.ToText() ?? "",
            _features.FastAdder, programs, _currentPid, LargeCache: _features.LargeCache, EveryGate: _features.EveryGate, MathChip: _features.MathChip, LargeGuard: _features.LargeGuard);
        MachineSnapshot snapshot = new MachineSnapshot(Snapshot.Save(_computer), disk.Copy(), notes);
        SyncPausedCircuit();
        return (snapshot, ReadScreen());
    }

    /// <summary>Goes back to that moment, drive C included. Unless <paramref name="runAfter"/> says otherwise, a machine that ran keeps running.</summary>
    internal void RestoreSnapshot(MachineSnapshot snapshot, BufferedDisk disk, bool? runAfter = null)
    {
        SymbolFile rom = SymbolFile.Parse(snapshot.Notes.RomSymbols);
        SymbolFile kernel = SymbolFile.Parse(snapshot.Notes.KernelSymbols);
        if (IsBare)
        {
            throw new InvalidDataException("The bare machine is on. Go back to TernDOS first, then load the moment.");
        }
        if (snapshot.Disk.Length != disk.SectorCount * 729)
        {
            // Before anything is changed: half a snapshot would be worse than none.
            throw new InvalidDataException("The disk in the snapshot has a different size.");
        }
        bool run = runAfter ?? (_running || !_powered);
        LeaveCircuit();
        _stopDue = false;
        _goal = null;
        _batch = null;
        RemoveRunTo();
        _typed.Clear();
        _mouse.Clear();
        _computer.HasMathChip = snapshot.Notes.MathChip;
        Snapshot.Restore(_computer, snapshot.Machine);
        disk.Restore(snapshot.Disk);
        ClearPrograms();
        // Files the machine had open in the shared folder belong to the state that is gone.
        _parts.CloseFiles?.Invoke();
        _debug.SetSystem(new InstalledParts(SystemBuilder.RomBase, rom, SystemBuilder.KernelBase, kernel));
        foreach (SnapshotProgram program in snapshot.Notes.Programs)
        {
            ProgramImage image = _debug.Load(program.Pid, program.Base, program.Size, program.Path);
            _symbols.Follow(image, program.Pid, null, isRead: false);
            SendAll(new ProgramEvent("program", "loaded", Describe(image)), WireJson.Default.ProgramEvent, toViewers: true);
        }
        _currentPid = snapshot.Notes.CurrentPid;
        CpuOptions before = _features.ToCpu();
        int on = _computer.Switches;
        _features = Protocol.Features.FromCfg(on) with
        {
            WaitStates = _computer.WaitStates,
            FastAdder = snapshot.Notes.FastAdder,
            LargeCache = snapshot.Notes.LargeCache,
            LargeGuard = snapshot.Notes.LargeGuard,
            EveryGate = snapshot.Notes.EveryGate,
            MathChip = snapshot.Notes.MathChip,
        };
        ChangeProcessor(before);
        _powered = true;
        _running = run;
        _stop = run ? null : new Protocol.StopInfo("pause", "Snapshot loaded");
        _trace.Clear();
        StartPacers();
        ResetMeasurement();
        SyncPausedCircuit();
        StateChanged();
    }

    /// <summary>Another drive C. What the system knows of the old one is in its memory, so a machine that is on starts again.</summary>
    internal void ChangeDisk(MemoryDisk wanted, BufferedDisk disk)
    {
        LeaveBare();
        LeaveCircuit();
        disk.Restore(wanted.Trytes);
        if (_powered)
        {
            PowerOn();
        }
    }

    /// <summary>
    /// The visible text page, 25 lines without the spaces at their ends. Of a graphics screen the line "(graphics)" and a
    /// line with the picture as a data address.
    /// </summary>
    internal string ReadScreen()
    {
        int mode = _computer.Video.Mode;
        if (mode != 0)
        {
            short[] pixels = new short[VideoDevice.PictureTrytes(mode)];
            _computer.Memory.ReadBlock(T3.Wrap18((long)MemorySystem.VramCentre + _computer.Video.Start), pixels);
            byte[] png = mode == 2 ? ScreenPng.WriteFine(pixels, _computer.Video.Palette) : ScreenPng.Write(pixels);
            return "(graphics)\ndata:image/png;base64," + Convert.ToBase64String(png);
        }
        StringBuilder text = new StringBuilder();
        StringBuilder line = new StringBuilder();
        for (int row = 0; row < VideoDevice.Rows; row++)
        {
            line.Clear();
            for (int column = 0; column < VideoDevice.Columns; column++)
            {
                int cell = MemorySystem.VramCentre + _computer.Video.Start + (2 * ((row * VideoDevice.Columns) + column));
                int character = _computer.Memory.ReadTryte(cell);
                line.Append(character >= 32 ? (char)character : ' ');
            }
            text.Append(line.ToString().TrimEnd()).Append('\n');
        }
        return text.ToString();
    }
}
