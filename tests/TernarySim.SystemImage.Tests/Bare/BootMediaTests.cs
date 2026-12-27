using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage.Bare;
using TernarySim.SystemImage.Tests.Kernel;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Bare;

/// <summary>A program on a boot disk or in the ROM starts when the computer is switched on, and there is no TernDOS.</summary>
public sealed class BootMediaTests
{
    /// <summary>Uses what a loader has to bring: code, data with a value, reserved memory that must be 0, the stack and an absolute address.</summary>
    private const string Program =
        """
                .text
        _start: LD    A, [first]
                LD    B, [empty]
                ADD   A, B
                MOV   X, second
                LD    B, [X]
                CALL  .sum
                ST    [result], A
                MOV   C, SP
        .stop:  HLT
                JMP   .stop
        .sum:   ADD   A, B
                RET
                .data
        first:  .word 40000
        second: .word 2
                .bss
        empty:  .space 2
        result: .space 2
        """;

    [Theory]
    [InlineData(null)]
    [InlineData(3_000_000)]                                          // in the upper RAM
    public void ADisk_StartsItThroughTheBiosAndTheBootSector(int? address)
    {
        BareProgram program = BareReader.FromAssembly("a.asm", Program, address);
        MemoryDisk disk = BootMedia.MakeDisk(program, SystemBuilder.BuildBoot(TestSystem.OsFolder));
        Computer computer = new Computer(new ComputerOptions { Disk = disk });
        computer.Memory.LoadRom(SystemBuilder.BuildRom(TestSystem.OsFolder).Program!.Image);
        Check(computer, program);
    }

    [Fact]
    public void ARom_StartsItAtTheFirstInstruction()
    {
        BareProgram program = BareReader.FromAssembly("a.asm", Program);
        Computer computer = new Computer(new ComputerOptions());
        computer.Memory.LoadRom(BootMedia.MakeRom(program));
        Check(computer, program);
    }

    [Fact]
    public void WhatDoesNotFit_IsRefusedWithAReason()
    {
        BareProgram big = BareReader.FromAssembly("a.asm", " HLT\n .bss\n .space 200000\n");
        Assert.Contains("243 sectors", Assert.Throws<BareProgramException>(() => BootMedia.MakeDisk(big, Boot)).Message);
        Assert.Contains("ROM", Assert.Throws<BareProgramException>(() => BootMedia.MakeRom(BareReader.FromAssembly("a.asm", " HLT\n .space 9900\n"))).Message);

        BareProgram onLoader = BareReader.FromAssembly("a.asm", " HLT\n", -789_500);
        Assert.Contains("boot sector", Assert.Throws<BareProgramException>(() => BootMedia.MakeDisk(onLoader, Boot)).Message);

        BareProgram picture = BareReader.FromNumbers("a.txt", "1000: 1 2\n1594323: 65 13\n");
        Assert.Contains("video memory", Assert.Throws<BareProgramException>(() => BootMedia.MakeDisk(picture, Boot)).Message);

        foreach (int first in new[] { -MemorySystem.RamMax, MemorySystem.UpperMin })
        {
            BareProgram lowest = BareReader.FromAssembly("a.asm", " HLT\n", first);
            string message = Assert.Throws<BareProgramException>(() => BootMedia.MakeDisk(lowest, Boot)).Message;
            Assert.Contains("RAM", message);
            int from = int.Parse(message.Split("load address from ")[1].Split(' ')[0]);
            BootMedia.MakeDisk(BareReader.FromAssembly("a.asm", " HLT\n", from), Boot);
        }
        Assert.Contains("end of the upper RAM", Assert.Throws<BareProgramException>(() => BareReader.FromAssembly("a.asm", " HLT\n .space 9\n", MemorySystem.UpperMax)).Messages[0].Message);
    }

    private static AssemblyOutput Boot => SystemBuilder.BuildBoot(TestSystem.OsFolder);

    private static void Check(Computer computer, BareProgram program)
    {
        // A restart finds whatever the last program left.
        Array.Fill(computer.Memory.Ram, (short)77);
        computer.Memory.ArraysChanged();
        computer.Reset();
        // The BIOS tries the whole memory first.
        StopReason reason = new FastEngine(computer).Run(100_000_000);
        Assert.True(reason == StopReason.Halted, $"{reason} at {computer.Cpu.Pc} after {computer.Cpu.Cycles} cycles, POST {computer.System.PostCode}");
        Assert.Equal(40_002, computer.Memory.ReadWord(program.Base + program.Symbols.Find("result")!.Value));
        Assert.Equal(program.Stack, computer.Cpu.Registers[(int)Reg.C + 4]);
        Assert.Equal(-1, computer.Cpu.Mode);
        Assert.InRange(computer.Cpu.Pc, program.Base, program.Base + program.Size);
    }
}
