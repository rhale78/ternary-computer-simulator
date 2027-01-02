using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Toolchain.Asm;

/// <summary>
/// Gives every item a size and an address. Relative jumps start short. Whenever one turns out not to reach its
/// target it grows, which can push other targets out of reach, so this repeats until nothing changes. Jumps
/// never shrink again; that is why it always ends. (A jump to a fixed number may therefore stay long although
/// it would just reach in the end. That costs one tryte and is still right.)
/// </summary>
internal sealed class Layout(AssemblyUnit unit, DiagnosticBag diagnostics, Evaluator evaluator, int baseAddress)
{
    /// <summary>All of the upper RAM. Nothing larger can be loaded. Until 2026-12-26 it was the RAM, 1,594,323.</summary>
    public const int SizeLimit = 4782969;

    private readonly List<(SectionKind Section, int Item)> _shortJumps = [];

    public int TextEnd { get; private set; }

    public int DataEnd { get; private set; }

    public int BssEnd { get; private set; }

    /// <summary>False when an error was reported.</summary>
    /// <param name="stop">Looked at between the rounds.</param>
    public bool Run(CancellationToken stop)
    {
        int errors = diagnostics.Errors;
        foreach (SectionKind section in Enum.GetValues<SectionKind>())
        {
            Span<Item> items = unit.Items(section);
            for (int i = 0; i < items.Length; i++)
            {
                try
                {
                    SetFirstSize(ref items[i]);
                }
                catch (AsmException error)
                {
                    diagnostics.Error(items[i].Location, error.Message);
                }
                if (items[i] is { Kind: ItemKind.Instruction, Sizing: Sizing.Relaxed })
                {
                    _shortJumps.Add((section, i));
                }
            }
        }
        if (diagnostics.Errors > errors)
        {
            return false;
        }
        do
        {
            Patience.Check(stop);
            if (!Place(false))
            {
                return false;
            }
        }
        while (GrowJumps());
        evaluator.LaidOut = true;
        return Place(true);
    }

    private void SetFirstSize(ref Item item)
    {
        switch (item.Kind)
        {
            case ItemKind.Instruction:
                if (item.Sizing == Sizing.Shortest)
                {
                    Value value = evaluator.Evaluate(item.First);
                    item.Form = value.Moves || value.Bases != 0 || value.Number is < -T3.TryteMax or > T3.TryteMax ? Form.L : Form.I;
                }
                if (item.Sizing == Sizing.Relaxed && Spaces.IsLibrary(evaluator.Evaluate(item.First).Space))
                {
                    (item.Form, item.Sizing) = (Form.L, Sizing.Fixed);
                }
                item.Size = 2 + (int)item.Form;
                break;
            case ItemKind.Pool:
                item.Size = item.Second.Count;
                break;
            case ItemKind.Tryte:
                item.Size = 1;
                break;
            case ItemKind.Word:
                item.Size = 2;
                break;
            case ItemKind.Space:
                item.Argument = Known(item.First);
                if (item.Argument is < 0 or > SizeLimit)
                {
                    throw new AsmException($".space takes 0 to {SizeLimit} trytes, not {item.Argument}.");
                }
                item.Size = item.Argument;
                break;
            case ItemKind.Align:
                item.Argument = Known(item.First);
                if (item.Argument is < 1 or > SizeLimit)
                {
                    throw new AsmException($".align takes 1 to {SizeLimit} trytes, not {item.Argument}.");
                }
                break;
            case ItemKind.Org:
                item.Argument = Known(item.First);
                break;
        }
    }

    private int Known(ExprRange expression)
    {
        Value value = evaluator.Evaluate(expression);
        if (value.Moves || value.Bases != 0)
        {
            throw new AsmException("This needs a plain constant. A label does not have its final address yet when the space is set aside.");
        }
        return value.Number;
    }

    /// <summary>Assigns addresses with the current sizes. The last pass also checks .org.</summary>
    private bool Place(bool isFinal)
    {
        int address = baseAddress;
        foreach (SectionKind section in Enum.GetValues<SectionKind>())
        {
            int start = address;
            foreach (ref Item item in unit.Items(section))
            {
                item.Address = address;
                if (item.Kind == ItemKind.Align)
                {
                    int rest = (address - start) % item.Argument;
                    item.Size = rest == 0 ? 0 : item.Argument - rest;
                }
                else if (item.Kind == ItemKind.Org)
                {
                    item.Size = Math.Max(0, item.Argument - address);
                    if (isFinal && item.Argument < address)
                    {
                        diagnostics.Error(item.Location, $".org {item.Argument} goes back: the code before it already reaches {address}, {address - item.Argument} trytes further.");
                        return false;
                    }
                }
                if ((long)address + item.Size - baseAddress > SizeLimit)
                {
                    diagnostics.Error(item.Location, $"The program is larger than the whole memory of {SizeLimit} trytes.");
                    return false;
                }
                address += item.Size;
            }
            switch (section)
            {
                case SectionKind.Text:
                    TextEnd = address;
                    evaluator.OwnStart = address;
                    break;
                case SectionKind.Data:
                    DataEnd = address;
                    break;
                default:
                    BssEnd = address;
                    break;
            }
        }
        return true;
    }

    /// <summary>Lengthens the jumps that do not reach their target. True when there were any.</summary>
    private bool GrowJumps()
    {
        // Jumps that still fit move to the front of the list; the rest are done.
        int kept = 0;
        for (int i = 0; i < _shortJumps.Count; i++)
        {
            (SectionKind section, int index) = _shortJumps[i];
            ref Item item = ref unit.Items(section)[index];
            int distance;
            try
            {
                distance = Distance(evaluator, item, item.First);
            }
            catch (AsmException)
            {
                // The emitter reports it, with final numbers.
                distance = 0;
            }
            if (distance is < -T3.TryteMax or > T3.TryteMax)
            {
                item.Form = Form.L;
                item.Size = 3;
            }
            else
            {
                _shortJumps[kept] = (section, index);
                kept++;
            }
        }
        bool grew = kept < _shortJumps.Count;
        _shortJumps.RemoveRange(kept, _shortJumps.Count - kept);
        return grew;
    }

    /// <summary>How far a target is from the next instruction, the way the processor counts.</summary>
    public static int Distance(Evaluator evaluator, in Item item, ExprRange target)
    {
        return T3.Wrap18((long)evaluator.Evaluate(target).Number - (item.Address + item.Size));
    }
}
