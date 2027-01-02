using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Machine;

/// <summary>What the machine starts from. Problem is a text for the user when something could not be built.</summary>
public sealed record InstalledSystem(short[] Rom, SymbolFile RomSymbols, SymbolFile KernelSymbols, string DiskPath, bool Rebuilt, string? Problem);
