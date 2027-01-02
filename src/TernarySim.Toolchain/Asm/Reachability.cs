using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Asm;

/// <summary>
/// Decides which .func blocks stay: those reached from the entry symbol or from anything outside blocks.
/// It follows every name that kept code mentions, so it is also the place that finds undefined symbols.
/// Mistakes in a library function nobody uses are not reported.
/// </summary>
internal sealed class Reachability(AssemblyUnit unit, DiagnosticBag diagnostics, IReadOnlyList<LibraryReference> libraries)
{
    private readonly Queue<FuncBlock> _waiting = [];

    public void Run(string entrySymbol, bool keepAll)
    {
        foreach (SectionKind section in Enum.GetValues<SectionKind>())
        {
            foreach (Item item in unit.Items(section))
            {
                if (item.Block < 0)
                {
                    Follow(item);
                }
            }
        }
        if (unit.FindSymbol(entrySymbol) is Symbol { Kind: SymbolKind.Label, Block: >= 0 } entry)
        {
            Keep(unit.Blocks[entry.Block]);
        }
        if (keepAll)
        {
            unit.Blocks.ForEach(Keep);
        }
        while (_waiting.TryDequeue(out FuncBlock? block))
        {
            foreach ((SectionKind section, int from, int to) in block.Parts)
            {
                foreach (Item item in unit.Items(section)[from..to])
                {
                    Follow(item);
                }
            }
        }
        DropTheRest();
    }

    private void Keep(FuncBlock block)
    {
        if (!block.Kept)
        {
            block.Kept = true;
            _waiting.Enqueue(block);
        }
    }

    private void Follow(in Item item)
    {
        Follow(item.First, item.Location);
        if (item.Kind == ItemKind.Instruction)
        {
            Follow(item.Second, item.Location);
        }
    }

    /// <summary>Constants made of constants can form long chains, so the places to return to are kept here and not on the stack.</summary>
    private void Follow(ExprRange expression, int location)
    {
        Stack<(ExprRange Expression, int Location, int Next)> open = new([(expression, location, 0)]);
        while (open.TryPop(out (ExprRange Expression, int Location, int Next) at))
        {
            if (at.Next >= at.Expression.Count)
            {
                continue;
            }
            open.Push(at with { Next = at.Next + 1 });
            ExprNode node = unit.NodesOf(at.Expression)[at.Next];
            if (node.Op != ExprOp.Symbol)
            {
                continue;
            }
            Symbol symbol = unit.Symbols[node.Value];
            if (symbol.Visited)
            {
                continue;
            }
            symbol.Visited = true;
            switch (symbol.Kind)
            {
                case SymbolKind.Undefined when Import(symbol):
                    break;
                case SymbolKind.Undefined:
                    diagnostics.Error(at.Location, Undefined(symbol));
                    break;
                case SymbolKind.Constant:
                    open.Push((symbol.Expression, symbol.Location, 0));
                    break;
                case SymbolKind.Label when symbol.Block >= 0:
                    Keep(unit.Blocks[symbol.Block]);
                    break;
            }
        }
    }

    private bool Import(Symbol symbol)
    {
        for (int i = 0; i < libraries.Count; i++)
        {
            if (libraries[i].Names.TryGetValue(symbol.Name, out LibraryName name))
            {
                (symbol.Kind, symbol.KnownValue, symbol.Space) = (SymbolKind.Imported, name.Offset, Spaces.Of(i, name.Part));
                return true;
            }
        }
        return false;
    }

    private void DropTheRest()
    {
        foreach (FuncBlock block in unit.Blocks)
        {
            if (block.Kept)
            {
                continue;
            }
            foreach ((SectionKind section, int from, int to) in block.Parts)
            {
                foreach (ref Item item in unit.Items(section)[from..to])
                {
                    item.Kind = ItemKind.Dropped;
                }
            }
        }
    }

    private string Undefined(Symbol symbol)
    {
        if (unit.Blocks.Exists(block => block.Name == symbol.Name))
        {
            return $"'{symbol.Name}' is not defined. There is a .func {symbol.Name}, but it needs the label {symbol.Name}: inside.";
        }
        int dot = symbol.IsLocal ? symbol.Name.LastIndexOf('.') : 0;
        string name = symbol.Name[dot..];
        // For a local name only its neighbours, under the same global label, are worth suggesting.
        IEnumerable<string> candidates = unit.Symbols
            .Where(other => other.Kind != SymbolKind.Undefined && other.IsLocal == symbol.IsLocal && other.Name.AsSpan().StartsWith(symbol.Name.AsSpan(0, dot)))
            .Select(other => other.Name[dot..]);
        string? near = Suggestions.Nearest(name, candidates);
        if (near is null)
        {
            string where = symbol.IsLocal && dot > 0 && symbol.Name[0] != '#' ? $" under the label {symbol.Name[..dot]}" : "";
            return $"'{name}' is not defined{where}.";
        }
        return string.Equals(near, name, StringComparison.OrdinalIgnoreCase)
            ? $"'{name}' is not defined. Did you mean '{near}'? Capital and small letters differ in symbols."
            : $"'{name}' is not defined. Did you mean '{near}'?";
    }
}
