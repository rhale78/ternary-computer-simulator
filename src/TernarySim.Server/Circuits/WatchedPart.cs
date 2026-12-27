using System.Runtime.InteropServices;
using TernarySim.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Circuits;

/// <summary>One entry of a browser's watch list, resolved against the design. Used by the machine thread only.</summary>
public sealed class WatchedPart
{
    private readonly InstanceNode _node;
    private readonly IFetProbe? _fets;
    private readonly byte _blockType;
    private readonly int _id;
    private readonly byte[] _levels;
    private readonly byte[] _previous;
    private readonly int[] _clockTrits;
    private bool _hasPrevious;

    private WatchedPart(int id, byte blockType, InstanceNode node, IFetProbe? fets)
    {
        _id = id;
        _blockType = blockType;
        _node = node;
        _fets = fets;
        int count = blockType == Block.Activity ? node.Children.Sum((InstanceNode c) => c.Nets.Length) : node.Nets.Length;
        _levels = new byte[count];
        _previous = blockType == Block.Activity ? new byte[count] : [];
        _clockTrits = blockType == Block.Activity ? [] : FindClock(node.Cell);
    }

    /// <returns>Null with a reason when the path does not exist or has nothing of this kind to show.</returns>
    public static WatchedPart? Resolve(WatchItem item, Design design, ITransistorSource transistors, out string? problem)
    {
        problem = null;
        InstanceNode? node = design.TryFind(item.Path ?? "");
        if (node is null)
        {
            problem = $"There is no part at '{item.Path}'.";
            return null;
        }
        switch (item.Kind)
        {
            case "nets":
                return new WatchedPart(item.Id, Block.Nets, node, null);
            case "activity":
                return new WatchedPart(item.Id, Block.Activity, node, null);
            case "fets":
                IFetProbe? probe = transistors.CreateProbe(node.Cell);
                if (probe is null)
                {
                    problem = $"{node.Cell.Title} at '{item.Path}' has no transistor view.";
                    return null;
                }
                return new WatchedPart(item.Id, Block.Fets, node, probe);
            default:
                problem = $"Unknown watch kind '{item.Kind}'.";
                return null;
        }
    }

    public void AddTo(FrameBuffer frame, ICircuitSimulator simulator, int phase)
    {
        frame.BeginBlock(_blockType, _id);
        switch (_blockType)
        {
            case Block.Nets:
                Span<byte> levels = frame.Reserve(_node.Nets.Length);
                simulator.CopyLevels(_node.Nets, levels);
                ShowClock(levels, phase);
                break;
            case Block.Fets:
                simulator.CopyLevels(_node.Nets, _levels);
                ShowClock(_levels, phase);
                _fets!.Fill(_levels, phase, frame.Reserve(_fets.PayloadLength));
                break;
            default:
                AddActivity(frame, simulator);
                break;
        }
        frame.EndBlock();
    }

    /// <summary>The simulators work in whole cycles and leave clock wires alone, so their level comes from the phase.</summary>
    private void ShowClock(Span<byte> levels, int phase)
    {
        byte level = phase switch { 0 => Level.Minus, 2 => Level.Plus, _ => Level.Zero };
        foreach (int trit in _clockTrits)
        {
            levels[trit] = level;
        }
    }

    private static int[] FindClock(CellDef cell)
    {
        if (cell is ModuleDef module)
        {
            return module.Nets.Where((NetDef n) => n.Role == NetRole.Clock)
                .SelectMany((NetDef n) => Enumerable.Range(n.Offset, n.Width)).ToArray();
        }
        return cell.Ports.Where((PortDef p) => p.Role == NetRole.Clock)
            .SelectMany((PortDef p) => Enumerable.Range(cell.PortOffset(p.Name), p.Width)).ToArray();
    }

    private void AddActivity(FrameBuffer frame, ICircuitSimulator simulator)
    {
        Span<float> shares = MemoryMarshal.Cast<byte, float>(frame.Reserve(_node.Children.Count * sizeof(float)));
        int offset = 0;
        for (int i = 0; i < shares.Length; i++)
        {
            int[] nets = _node.Children[i].Nets;
            Span<byte> now = _levels.AsSpan(offset, nets.Length);
            Span<byte> before = _previous.AsSpan(offset, nets.Length);
            simulator.CopyLevels(nets, now);
            int changed = 0;
            if (_hasPrevious)
            {
                for (int k = 0; k < now.Length; k++)
                {
                    changed += now[k] == before[k] ? 0 : 1;
                }
            }
            shares[i] = nets.Length == 0 ? 0 : (float)changed / nets.Length;
            now.CopyTo(before);
            offset += nets.Length;
        }
        _hasPrevious = true;
    }
}
