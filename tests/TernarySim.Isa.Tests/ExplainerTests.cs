using System.Text.RegularExpressions;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Isa.Tests;

public sealed partial class ExplainerTests
{
    [GeneratedRegex(@"\b(SP|FP|A|B|C|D|E|X|Y)\b")]
    private static partial Regex RegisterNames();

    [GeneratedRegex(@"\b(EPC|EFL|IVEC|CFG|CAUSE|CYC|SCR0|SCR1)\b")]
    private static partial Regex SpecialNames();

    private static IEnumerable<Instruction> WholeInstructionSet()
    {
        foreach (OpInfo info in InstructionSet.All)
        {
            foreach (Form form in Enum.GetValues<Form>().Where(info.Allows))
            {
                for (int fields = -40; fields <= 40; fields++)
                {
                    int rs = T3.Mask(fields, 4);
                    int rd = T3.Shr(fields - rs, 2);
                    int[] constants = form == Form.R ? [0] : [0, 1, -1, 5, -5, 28, 9841, -9841];
                    foreach (int constant in constants)
                    {
                        yield return new Instruction(info.Op, form, rd, rs, constant);
                    }
                }
            }
        }
    }

    [Fact]
    public void TheSentenceNamesExactlyTheRegistersThatAreTouched()
    {
        foreach (Instruction i in WholeInstructionSet())
        {
            Explanation e = Explainer.Explain(i, 1000);
            Place[] touched = [.. Effects.Reads(i), .. Effects.Writes(i)];
            string[] registers = Names(touched, PlaceKind.Register, Disassembler.RegisterName);
            Assert.True(registers.SequenceEqual(Found(RegisterNames(), e.Sentence)), $"{Disassembler.Format(i, 1000)}: {e.Sentence}");
            string[] specials = Names(touched, PlaceKind.Special, Disassembler.SpecialName);
            string[] said = Found(SpecialNames(), e.Sentence);
            // CYC cannot be written, and the sentence says so. An entry of the page guard is written under the name CAUSE.
            string[] extra = i.Op == Op.Mts ? [Disassembler.SpecialName(i.Rs)] : [];
            Assert.True(specials.Union(extra).Except(["FLAGS"]).Order().SequenceEqual(said), $"{Disassembler.Format(i, 1000)}: {e.Sentence}");
        }
    }

    [Fact]
    public void TheFlagsNamedAreTheOnesThatAreTouched()
    {
        foreach (Instruction i in WholeInstructionSet())
        {
            Explanation e = Explainer.Explain(i, 1000);
            string text = Disassembler.Format(i, 1000);
            Flag[] written = Effects.Writes(i).Where((Place p) => p.Kind == PlaceKind.Flag).Select((Place p) => (Flag)p.Number).ToArray();
            Assert.True(written.Contains(Flag.S) == e.Flags.Contains("Sign"), $"{text}: {e.Flags}");
            Assert.True(written.Contains(Flag.C) == e.Flags.Contains("arry"), $"{text}: {e.Flags}");
            Assert.True(written.Contains(Flag.I) == e.Flags.Contains("nterrupts"), $"{text}: {e.Flags}");
            Assert.True(written.Contains(Flag.M) == e.Flags.Contains("ode"), $"{text}: {e.Flags}");
            Assert.True((written.Length == 0) == (e.Flags == "Leaves the flags as they are."), $"{text}: {e.Flags}");
            Flag[] read = Effects.Reads(i).Where((Place p) => p.Kind == PlaceKind.Flag).Select((Place p) => (Flag)p.Number).ToArray();
            if (read.Length < 4)
            {
                Assert.True(read.Contains(Flag.S) == e.Sentence.Contains("sign flag"), $"{text}: {e.Sentence}");
                Assert.True(read.Contains(Flag.C) == e.Sentence.Contains("carry flag"), $"{text}: {e.Sentence}");
            }
            else
            {
                Assert.Contains("flags", e.Sentence);
            }
        }
    }

    [Fact]
    public void EverySentenceIsOne()
    {
        foreach (Instruction i in WholeInstructionSet())
        {
            Explanation e = Explainer.Explain(i, 1000, (int address) => address == 1007 ? "loop" : null, (int port) => "keyboard DATA");
            foreach (string text in (string[])[e.Sentence, e.Flags, e.Form, .. e.Note is null ? [] : new[] { e.Note }])
            {
                Assert.Matches(@"^[A-Z0-9].*\.$", text);
                Assert.DoesNotContain("  ", text);
                Assert.DoesNotContain("..", text);
            }
            Assert.InRange(e.Sentence.Length, 10, 210);
            Assert.InRange(e.Flags.Length, 10, 170);
            Assert.InRange(e.Note?.Length ?? 0, 0, 130);
        }
    }

    [Theory]
    [InlineData(Op.Ldp, Form.R, 0, -1, 0, "Loads the word at the address in X into A, then adds 2 to X.")]
    [InlineData(Op.Ldp, Form.R, -1, -1, 0, "Loads the word at the address in X into X. The step of 2 is lost, because X keeps what was loaded.")]
    [InlineData(Op.Sttm, Form.R, 1, -2, 0, "Takes 1 from Y, then stores the low tryte of B at the address in Y.")]
    [InlineData(Op.Stm, Form.R, 0, -4, 0, "Pushes A onto the stack: takes 2 from SP, then stores A as a word at the address in SP.")]
    [InlineData(Op.Ldp, Form.R, 0, -4, 0, "Pops the top of the stack into A: loads the word at the address in SP, then adds 2 to SP.")]
    [InlineData(Op.Ld, Form.I, 0, -3, 4, "Loads the word at the address FP + 4 into A.")]
    [InlineData(Op.Stt, Form.I, 3, -1, -7, "Stores the low tryte of D at the address X - 7.")]
    [InlineData(Op.Lda, Form.L, 1, 0, 810, "Loads the word at total (address 810) into B.")]
    [InlineData(Op.Mov, Form.R, 0, 1, 0, "Copies B into A.")]
    [InlineData(Op.Mov, Form.I, 0, 0, 5, "Puts 5 into A.")]
    [InlineData(Op.Mov, Form.L, 0, 0, 810, "Puts 810 (total) into A.")]
    [InlineData(Op.Add, Form.R, 0, 1, 0, "Adds B to A.")]
    [InlineData(Op.Add, Form.R, 0, 0, 0, "Adds A to itself.")]
    [InlineData(Op.Add, Form.I, 0, 0, -5, "Adds -5 to A.")]
    [InlineData(Op.Sub, Form.I, 0, 1, 5, "Works out B - 5 and puts the result into A.")]
    [InlineData(Op.Sbb, Form.R, 0, 1, 0, "Works out A - B plus the carry flag and puts the result into A.")]
    [InlineData(Op.Cmp, Form.I, 0, 2, 7, "Compares C with 7: works out C - 7 and keeps only the flags.")]
    [InlineData(Op.Shl, Form.I, 0, 0, 2, "Shifts A left by 2 trits, which multiplies it by 9.")]
    [InlineData(Op.Shr, Form.I, 0, 0, -2, "Shifts A left by 2 trits, which multiplies it by 9.")]
    [InlineData(Op.Shr, Form.I, 0, 1, 1, "Shifts B right by 1 trit, which divides it by 3 and rounds to the nearest number, and puts the result into A.")]
    [InlineData(Op.Jmp, Form.I, 0, 2, 5, "If the sign flag is - (less), goes on at loop (address 1007), otherwise with the next instruction.")]
    [InlineData(Op.Jmp, Form.R, 1, 0, 0, "Goes on at the address in B.")]
    [InlineData(Op.Call, Form.I, 0, 0, 5, "Calls loop (address 1007): takes 2 from SP, stores the address of the next instruction there, 1002, and goes on at the target.")]
    [InlineData(Op.Djnz, Form.I, 2, 0, 5, "Takes 1 from C. If C is then not 0, goes on at loop (address 1007), otherwise with the next instruction.")]
    [InlineData(Op.In, Form.I, 0, 0, 27, "Reads port 27 (keyboard DATA) into A.")]
    [InlineData(Op.Set, Form.R, 0, 3, 0, "Puts 1 into A if the sign flag is 0 (equal), else 0.")]
    public void SomeSentencesInFull(Op op, Form form, int rd, int rs, int constant, string expected)
    {
        Explanation e = Explainer.Explain(new Instruction(op, form, rd, rs, constant), 1000,
            (int address) => address == 1007 ? "loop" : address == 810 ? "total" : null, (int port) => port == 27 ? "keyboard DATA" : "no device");
        Assert.Equal(expected, e.Sentence);
    }

    [Fact]
    public void WhatIsNoInstructionIsExplainedToo()
    {
        Explanation e = Explainer.Explain(Instruction.Decode(0, 5, 0), 1000);
        Assert.StartsWith("This is no instruction", e.Sentence);
    }

    private static string[] Names(Place[] places, PlaceKind kind, Func<int, string> name)
    {
        IEnumerable<string> direct = places.Where((Place p) => p.Kind == kind).Select((Place p) => name(p.Number));
        return direct.Distinct().Order().ToArray();
    }

    private static string[] Found(Regex names, string text)
    {
        return names.Matches(text).Select((Match m) => m.Value).Distinct().Order().ToArray();
    }
}
