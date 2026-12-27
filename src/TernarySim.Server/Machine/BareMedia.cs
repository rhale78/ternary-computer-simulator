using System.Text.Json.Serialization;
using TernarySim.Core;
using TernarySim.SystemImage.Bare;
using TernarySim.Toolchain.Asm;

namespace TernarySim.Server.Machine;

/// <summary>Where a bare program is when the computer is switched on.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BareStart>))]
public enum BareStart
{
    /// <summary>In RAM already, which no real computer can do, and the processor stands before its first instruction.</summary>
    [JsonStringEnumMemberName("memory")]
    Memory,

    /// <summary>On a disk. The BIOS loads the boot sector, and that loads the program.</summary>
    [JsonStringEnumMemberName("disk")]
    Disk,

    /// <summary>In the ROM, in place of the BIOS.</summary>
    [JsonStringEnumMemberName("rom")]
    Rom,
}

/// <param name="Disk">Null unless it starts from there.</param>
/// <param name="Rom">Null unless it starts from there.</param>
internal sealed record BareMedia(BareStart From, ISectorStore? Disk, short[]? Rom)
{
    public static BareMedia InMemory { get; } = new BareMedia(BareStart.Memory, null, null);

    /// <param name="boot">Translates the boot sector. Only called for a disk.</param>
    /// <exception cref="BareProgramException">The program does not fit there.</exception>
    public static BareMedia Of(BareProgram program, BareStart from, Func<AssemblyOutput> boot)
    {
        return from switch
        {
            BareStart.Disk => new BareMedia(from, BootMedia.MakeDisk(program, boot()), null),
            BareStart.Rom => new BareMedia(from, null, BootMedia.MakeRom(program)),
            _ => InMemory,
        };
    }
}
