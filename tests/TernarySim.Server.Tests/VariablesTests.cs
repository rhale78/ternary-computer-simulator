using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Tests;

/// <summary>What the page learns about the variables of a C program that stands still somewhere.</summary>
public sealed class VariablesTests
{
    private const int Base = 2000;

    private const string Source = """
        struct point { int x; char tag; struct point *next; };
        struct point list[3];
        int total = 7;
        int table[2][3];
        float ratio = 0.5;
        int stop(int n) { return n; }
        int work(int a, char *name, struct point *p) {
            static int calls = 40;
            int v[60];
            char text[6];
            struct point here;
            float f = 1.5;
            int late;
            int i;
            for (i = 0; i < 60; i++) { v[i] = i * i; }
            text[0] = 'h'; text[1] = 'i'; text[2] = 0;
            here.x = a; here.tag = 'q'; here.next = p;
            calls++;
            stop(v[3] + here.x + f);
            late = stop(calls + *text + here.next->x);
            return late + v[2] + f;
        }
        int main(void) {
            int outer = 99;
            int again;
            list[1].x = 11; list[1].next = &list[2]; list[2].x = 22;
            again = work(5, "text here", &list[1]);
            stop(again);
            return outer + again + total + table[1][2] + (int)ratio;
        }
        """;

    private readonly Computer _computer = new Computer(new ComputerOptions());
    private readonly DebugInfo _debug;
    private readonly ProgramImage _image;

    /// <summary>
    /// The code of a shared library is an image of its own, and its variables are found through the base word, for the program that runs.
    /// </summary>
    [Fact]
    public void NamesOfASharedLibrary()
    {
        const int Code = 400_000;
        const int Variables = 500_000;
        SharedLibrary library = Assert.Single(SharedLibraryBuilder.BuildAll(OsFolder()).Libraries, (SharedLibrary one) => one.File.Name == "STDC");
        _computer.Memory.WriteBlock(Code, library.File.Shared);
        ProgramImage image = _debug.Load(-Code, Code, library.File.Shared.Length, @"C:\STORE\STDC\1.0.0\-4711.LIB");
        image.Symbols = SymbolFile.Parse(library.Symbols.ToText());
        _computer.Memory.WriteWord(Code, Variables);

        Assert.Equal("STDC 1.0.0", image.Name);
        Assert.Equal(Code + library.Reference.Names["printf"].Offset, _debug.FindSymbol("printf"));
        Assert.Equal("printf+4", _debug.NameWithOffset(Code + library.Reference.Names["printf"].Offset + 4));
        int errno = Variables + library.Reference.Names["errno"].Offset;
        Assert.Equal(errno, _debug.FindSymbol("errno"));
        Assert.Equal("errno", _debug.NameWithOffset(errno));
        Assert.Equal("errno", _debug.ExactName(errno));
        Assert.Null(_debug.ExactName(Variables + library.File.VariablesSize));
        Assert.Equal((Variables + library.File.VariablesSize).ToString(), _debug.NameWithOffset(Variables + library.File.VariablesSize));
        // Another program gets the processor.
        _computer.Memory.WriteWord(Code, Variables + 1000);
        Assert.Equal(errno + 1000, _debug.FindSymbol("errno"));
        ImageDto described = _debug.DescribeImages().Single((ImageDto one) => one.Id == image.Id);
        Assert.Contains(described.Functions, (FunctionDto f) => f.Name == "printf");
        Assert.DoesNotContain(described.Functions, (FunctionDto f) => f.Name == "errno");
        Assert.Contains(errno + 1000, _debug.Labels());
        Assert.DoesNotContain(Code + library.Symbols.Find("errno")!.Value, _debug.Labels());
        // No program uses it any more, so nobody has variables of it.
        _computer.Memory.WriteWord(Code, 0);
        Assert.Equal((errno + 1000).ToString(), _debug.NameWithOffset(errno + 1000));
        Assert.DoesNotContain(library.Reference.Names["errno"].Offset, _debug.Labels());
        _debug.End(-Code);
        Assert.Null(image.Pid);
    }

    public VariablesTests()
    {
        _debug = new DebugInfo(_computer);
        AssemblyOutput output = ProgramBuilder.Build([new SourceText("work.c", Source)], Path.Combine(OsFolder(), "lib"), optimize: false);
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        short[] trytes = output.Program!.RelocateTo(Base);
        _computer.Memory.WriteBlock(Base, trytes);
        int size = trytes.Length + output.Program.BssSize;
        _image = _debug.Load(1, Base, size, @"C:\WORK.EXE");
        _image.Symbols = SymbolFile.Parse(output.Symbols!.ToText());
        _computer.Cpu.Pc = Base + _image.Symbols.Find("main")!.Value;
        _computer.Cpu.Registers[0] = 100_000;
        RunTo("stop");
    }

    private static string OsFolder()
    {
        string folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "os", "lib")))
        {
            folder = Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar)) ?? throw new DirectoryNotFoundException("os/lib");
        }
        return Path.Combine(folder, "os");
    }

    private void RunTo(string function)
    {
        FastEngine engine = new FastEngine(_computer);
        int address = Base + _image.Symbols!.Find(function)!.Value;
        do
        {
            engine.Step();
        }
        while (_computer.Cpu.Pc != address);
    }

    private VariableDto Variable(int frame, string name)
    {
        return Assert.Single(_debug.Stack()[frame].Variables!, (VariableDto v) => v.Name == name);
    }

    private EvaluateResult Watch(string expression)
    {
        return _debug.Watch(expression, null);
    }

    [Fact]
    public void FramesHaveTheirVariables()
    {
        StackFrameDto[] stack = _debug.Stack();
        Assert.Equal(["stop", "work", "main"], stack.Select((StackFrameDto f) => f.Function));
        Assert.Equal(["n"], stack[0].Variables!.Select((VariableDto v) => v.Name));
        Assert.Equal(["a", "name", "p", "v", "text", "here", "f", "late", "i", "calls"], stack[1].Variables!.Select((VariableDto v) => v.Name));
        Assert.Equal((5, "int", "parameter", "known"), (Variable(1, "a").Value, Variable(1, "a").Type, Variable(1, "a").Role, Variable(1, "a").State));
        Assert.Equal((41, "static"), (Variable(1, "calls").Value, Variable(1, "calls").Role));
        Assert.Equal((null, "unset"), (Variable(1, "late").Value, Variable(1, "late").State));
        Assert.Equal((99, "int", "local"), (Variable(2, "outer").Value, Variable(2, "outer").Type, Variable(2, "outer").Role));
        Assert.Equal("unset", Variable(2, "again").State);
    }

    [Fact]
    public void TypesReadAsInC()
    {
        Assert.Equal(["int", "char *", "struct point *", "int[60]", "char[6]", "struct point", "float", "int", "int", "int"], _debug.Stack()[1].Variables!.Select((VariableDto v) => v.Type));
    }

    [Fact]
    public void TextsAreShownAsTexts()
    {
        Assert.Equal("hi", string.Concat(Variable(1, "text").Text!.Select((int c) => (char)c)));
        Assert.Equal("text here", string.Concat(Variable(1, "name").Text!.Select((int c) => (char)c)));
        Assert.Null(Variable(1, "v").Text);
    }

    [Fact]
    public void StructsAndArraysTellWhenSomethingInsideChanges()
    {
        VariableDto here = Variable(1, "here");
        VariableDto v = Variable(1, "v");
        Assert.NotNull(here.Contents);
        Assert.NotNull(v.Contents);
        Assert.Equal((here.Contents, v.Contents), (Variable(1, "here").Contents, Variable(1, "v").Contents));
        Assert.Null(Variable(1, "a").Contents);
        Assert.Null(Variable(1, "p").Contents);

        // The last member of the struct, and an element behind the first page.
        PartsDto members = _debug.Open(_image.Id, here.Code, here.Address!.Value, 0, 50);
        _computer.Memory.WriteTryte(members.Items[1].Address!.Value, 'r');
        Assert.NotEqual(here.Contents, Variable(1, "here").Contents);
        Assert.Equal(v.Contents, Variable(1, "v").Contents);
        _computer.Memory.WriteTryte(members.Items[1].Address!.Value, 'q');
        Assert.Equal(here.Contents, Variable(1, "here").Contents);
        _computer.Memory.WriteWord(v.Address!.Value + (2 * 59), -1);
        Assert.NotEqual(v.Contents, Variable(1, "v").Contents);

        // Two values that change places are a change too.
        _computer.Memory.WriteWord(v.Address!.Value + (2 * 59), 59 * 59);
        _computer.Memory.WriteWord(v.Address!.Value, 1);
        _computer.Memory.WriteWord(v.Address!.Value + 2, 0);
        Assert.NotEqual(v.Contents, Variable(1, "v").Contents);
    }

    [Fact]
    public void ArraysStructsAndPointersCanBeOpened()
    {
        VariableDto v = Variable(1, "v");
        Assert.Equal((60, null), (v.Parts, v.Value));
        PartsDto page = _debug.Open(_image.Id, v.Code, v.Address!.Value, 50, 50);
        Assert.Equal(60, page.Total);
        Assert.Equal(["[50]", "[51]"], page.Items.Take(2).Select((VariableDto i) => i.Name));
        Assert.Equal([2500, 2601], page.Items.Take(2).Select((VariableDto i) => i.Value!.Value));
        Assert.Equal(10, page.Items.Length);

        VariableDto p = Variable(1, "p");
        Assert.Equal((3, "list[1]"), (p.Parts, p.Target));
        VariableDto[] members = _debug.Open(_image.Id, p.Code, p.Value!.Value, 0, 50).Items;
        Assert.Equal(["x", "tag", "next"], members.Select((VariableDto m) => m.Name));
        Assert.Equal(11, members[0].Value);
        Assert.Equal(22, _debug.Open(_image.Id, members[2].Code, members[2].Value!.Value, 0, 50).Items[0].Value);
        // The last one points to nothing.
        VariableDto last = _debug.Open(_image.Id, members[2].Code, members[2].Value!.Value, 0, 50).Items[2];
        Assert.Equal((0, 0), (last.Value, last.Parts));
    }

    [Fact]
    public void DamagedRequestsAreAnsweredWithNothing()
    {
        foreach (string code in (string[])["", "*", "#9", "[", "[99999999999]i", "[3", "[1000000000]#1", new string('*', 5000) + "i", "nonsense"])
        {
            Assert.True(_debug.Open(_image.Id, code, 193_710_244, -5, 1_000_000).Items.Length <= DebugInfo.MostParts);
        }
        Assert.Empty(_debug.Open("nothing", "i", 0, 0, 10).Items);
    }

    [Theory]
    [InlineData("a", 5)]
    [InlineData("a * 2 + i", 70)]
    [InlineData("v[3]", 9)]
    [InlineData("v[a + 1] + 1", 37)]
    [InlineData("p->x", 11)]
    [InlineData("p->next->x", 22)]
    [InlineData("here.x", 5)]
    [InlineData("here.next->tag", 0)]
    [InlineData("list[1].next->x - 2", 20)]
    [InlineData("(*p).x", null)]
    [InlineData("*text", 104)]
    [InlineData("total", 7)]
    [InlineData("table[1][2]", 0)]
    [InlineData("[total] + total", 14)]
    [InlineData("[list + 5]", 11)]
    [InlineData("calls == 41 && a < 6", 1)]
    [InlineData("tryte[total]", 7)]
    [InlineData("late", null)]
    [InlineData("v[2", null)]
    [InlineData("a->x", null)]
    [InlineData("p->nothing", null)]
    [InlineData("here * 2", null)]
    [InlineData("f + 1", null)]
    [InlineData("nobody", null)]
    public void WatchesKnowLocalVariables(string expression, int? value)
    {
        // "stop" has only n, so look from inside of work.
        FinishStop();
        EvaluateResult result = Watch(expression);
        Assert.Equal(value, result.Value is double number ? (int)number : null);
        Assert.Equal(value is null && expression != "late", result.Error is not null);
    }

    /// <summary>Runs until the first call of stop has returned.</summary>
    private void FinishStop()
    {
        FastEngine engine = new FastEngine(_computer);
        int back = _debug.ReturnAddress()!.Value;
        do
        {
            engine.Step();
        }
        while (_computer.Cpu.Pc != back);
    }

    [Fact]
    public void AWatchOfAPlaceKnowsItsType()
    {
        FinishStop();
        Assert.Equal(("float", "f"), (Watch("f").Variable!.Type, Watch("f").Variable!.Code));
        Assert.Equal("float", Watch("ratio").Variable!.Type);
        Assert.Equal((3, "struct point"), (Watch("here").Variable!.Parts, Watch("here").Variable!.Type));
        Assert.Equal("unset", Watch("late").Variable!.State);
        Assert.Null(Watch("a + 1").Variable);
        Assert.Null(Watch("A").Variable);
        Assert.Equal(_computer.Cpu.Registers[4], (int)Watch("A").Value!.Value);
        Assert.Contains("float", Watch("f + 1").Error);
        Assert.Contains("struct", Watch("here * 2").Error);
        Assert.Contains("nothing", Watch("p->nothing").Error);
    }

    /// <summary>A name in the listing means the variable of that function, not one with the same name elsewhere.</summary>
    [Fact]
    public void ANameInALineBelongsToTheFunctionOfTheLine()
    {
        EvaluateResult At(string name, int line)
        {
            return _debug.Watch(name, new SourcePlace(_image.Id, "work.c", line));
        }
        Assert.Equal(5, At("a", 17).Value);
        Assert.Equal(99, At("outer", 25).Value);
        Assert.Equal(7, At("total", 25).Value);
        Assert.NotNull(At("outer", 17).Error);
        Assert.NotNull(At("a", 25).Error);
        Assert.Null(At("stop", 27).Variable);
        RunTo("stop");
        RunTo("stop");
        // Now work is over.
        Assert.NotNull(At("a", 17).Error);
    }
}
