namespace TernarySim.Circuits.Transistors;

/// <summary>
/// Draws a cell the way a textbook does: +5 V above, -5 V below, the output line half way, P networks above it, N networks
/// below, and the 0 V network beside them on a short rail of its own. Decoders come first, inputs are at the left edge and
/// the output at the right. Every gate starts with a name label; a label becomes a wire wherever a short one with few
/// crossings can be found.
/// </summary>
internal sealed class SchematicPlacer
{
    /// <summary>Grid units between the channel ends of a device.</summary>
    private const int DeviceHeight = 4;

    /// <summary>From the channel to the gate pin.</summary>
    private const int GateReach = 3;

    /// <summary>Room to the right of a channel for the device name.</summary>
    private const int NameRoom = 2;

    /// <summary>Free lane between the devices and the rails, where wires can pass.</summary>
    private const int RailLane = 2;

    private const int RowPitch = 14;
    private const int PassReach = 7;
    private const int StageGap = 2;
    private const int BandGap = 3;
    private const int PinRoom = 2;

    private sealed class Label
    {
        public required int Node { get; init; }
        public required GridPoint At { get; init; }
        public required LabelSide Side { get; init; }
        public required string Text { get; init; }

        /// <summary>True for gates that keep their name instead of a wire, because the drawing would get crowded.</summary>
        public bool Fixed { get; init; }

        public IEnumerable<GridPoint> Area()
        {
            int width = Schematic.TextWidth(Text);
            return Side switch
            {
                LabelSide.Left => Enumerable.Range(1, width).Select((int i) => new GridPoint(At.X - i, At.Y)),
                LabelSide.Right => Enumerable.Range(1, width).Select((int i) => new GridPoint(At.X + i, At.Y)),
                LabelSide.Above => Enumerable.Range(0, width + 1).Select((int i) => new GridPoint(At.X - (width / 2) + i, At.Y - 1)),
                _ => Enumerable.Range(0, width + 1).Select((int i) => new GridPoint(At.X - (width / 2) + i, At.Y + 1)),
            };
        }
    }

    private readonly TransistorCircuit _circuit;
    private readonly int _maxCrossings;
    private readonly WireGrid _grid = new WireGrid();
    private readonly PlacedDevice?[] _devices;
    private readonly Dictionary<GridPoint, int> _deviceEnds = new Dictionary<GridPoint, int>();
    private readonly List<Label> _labels = new List<Label>();
    private readonly List<SchematicRail> _rails = new List<SchematicRail>();
    private readonly List<SchematicPin> _pins = new List<SchematicPin>();

    /// <param name="circuit">The cell to draw.</param>
    /// <param name="maxCrossings">How many wires a single connection may cross before it stays a name label.</param>
    public SchematicPlacer(TransistorCircuit circuit, int maxCrossings)
    {
        _circuit = circuit;
        _maxCrossings = maxCrossings;
        _devices = new PlacedDevice?[circuit.Devices.Count];
    }

    public Schematic Run()
    {
        PlaceStages();
        PlaceRemainingInputs();
        ReplaceLabelsByWires();
        TidyLabels();
        return Export();
    }

    private void PlaceStages()
    {
        CircuitStage? outputStage = _circuit.Stages.LastOrDefault((CircuitStage s) => s.Output == _circuit.Output && !s.IsFeedback);
        GridPoint outputEnd = default;
        int left = PinRoom;
        int right = 0;
        IGrouping<int, CircuitStage>[] columns = _circuit.Stages.GroupBy((CircuitStage s) => s.Column).OrderBy((IGrouping<int, CircuitStage> c) => c.Key).ToArray();
        int[] heights = columns.Select((IGrouping<int, CircuitStage> c) => BandsOf(c).Sum((List<CircuitStage> b) => BandUp(b) + BandDown(b) + BandGap) - BandGap).ToArray();
        for (int c = 0; c < columns.Length; c++)
        {
            int top = (heights.Max() - heights[c]) / 2;
            foreach (List<CircuitStage> band in BandsOf(columns[c]))
            {
                int middle = top + BandUp(band);
                int x = left;
                int? runStart = null;
                GridPoint? previousEnd = null;
                for (int i = 0; i < band.Count; i++)
                {
                    CircuitStage stage = band[i];
                    GridPoint? joined = i > 0 && LeadOf(stage) == band[i - 1].Output ? previousEnd : null;
                    int start = x;
                    GridPoint end = stage is StaticStage s
                        ? PlaceStatic(s, x, middle, middle - RailUp(band), middle + RailDown(band), joined)
                        : PlacePass((PassStage)stage, x, middle, joined);
                    if (stage is StaticStage)
                    {
                        runStart ??= start;
                    }
                    if (runStart is int from && (i == band.Count - 1 || band[i + 1] is not StaticStage))
                    {
                        AddRail(TransistorCircuit.RailPlus, from, end.X - 1, middle - RailUp(band));
                        AddRail(TransistorCircuit.RailMinus, from, end.X - 1, middle + RailDown(band), true);
                        runStart = null;
                    }
                    bool joinsNext = i < band.Count - 1 && LeadOf(band[i + 1]) == stage.Output;
                    if (joinsNext && _circuit.Devices.Any((Transistor d) => d.Gate == stage.Output && d.Stage != band[i + 1].Id))
                    {
                        // The wire goes on to the next stage, but others read it too, so it needs room for its name.
                        int width = Schematic.TextWidth(_circuit.Nodes[stage.Output].Name);
                        GridPoint named = end with { X = end.X + width + 1 };
                        _grid.AddLine(stage.Output, end, named);
                        AddLabel(stage.Output, end with { X = end.X + (width / 2) }, LabelSide.Above);
                        end = named;
                    }
                    x = end.X + (joinsNext ? 0 : StageGap);
                    if (stage == outputStage)
                    {
                        outputEnd = end;
                    }
                    else if (!joinsNext)
                    {
                        AddLabel(stage.Output, end, LabelSide.Right);
                        x += Schematic.TextWidth(_circuit.Nodes[stage.Output].Name);
                    }
                    previousEnd = end;
                }
                right = Math.Max(right, x);
                top += BandUp(band) + BandDown(band) + BandGap;
            }
            left = right + StageGap;
        }
        GridPoint pin = new GridPoint(right + 1, outputEnd.Y);
        _grid.AddLine(_circuit.Output, outputEnd, pin);
        AddCellPin(_circuit.Output, pin, false);
    }

    private static IEnumerable<List<CircuitStage>> BandsOf(IEnumerable<CircuitStage> column)
    {
        return column.GroupBy((CircuitStage s) => s.Band).OrderBy((IGrouping<int, CircuitStage> b) => b.Key).Select((IGrouping<int, CircuitStage> b) => b.ToList());
    }

    private static int HeightOf(SwitchNetwork? network)
    {
        return (network?.Height ?? 0) * DeviceHeight;
    }

    private static int RailUp(List<CircuitStage> band)
    {
        return band.OfType<StaticStage>().Select((StaticStage s) => Math.Max(HeightOf(s.PullUp) + RailLane, s.Middle is null ? 0 : HeightOf(s.Middle) + RailLane + 2)).DefaultIfEmpty(0).Max();
    }

    private static int RailDown(List<CircuitStage> band)
    {
        return band.OfType<StaticStage>().Select((StaticStage s) => HeightOf(s.PullDown) + RailLane).DefaultIfEmpty(0).Max();
    }

    private static int BandUp(List<CircuitStage> band)
    {
        return Math.Max(RailUp(band) + 1, PassUp(band));
    }

    private static int BandDown(List<CircuitStage> band)
    {
        return Math.Max(RailDown(band) + 1, PassUp(band));
    }

    private static int PassUp(List<CircuitStage> band)
    {
        return band.OfType<PassStage>().Select((PassStage p) => ((p.Rows.Count - 1) * RowPitch / 2) + PassReach).DefaultIfEmpty(0).Max();
    }

    /// <summary>The node that enters a stage on the output line, so that it can be wired straight to the stage before.</summary>
    private int LeadOf(CircuitStage stage)
    {
        switch (stage)
        {
            case StaticStage { PullUp: DeviceSwitch up, PullDown: DeviceSwitch down } when _circuit.Devices[up.Device].Gate == _circuit.Devices[down.Device].Gate:
                return _circuit.Devices[up.Device].Gate;
            case PassStage pass when pass.Rows.Count % 2 == 1:
                return pass.Rows[pass.Rows.Count / 2].From;
            default:
                return -1;
        }
    }

    /// <returns>The right end of the output line.</returns>
    private GridPoint PlaceStatic(StaticStage stage, int x, int middle, int railTop, int railBottom, GridPoint? joined)
    {
        int lead = LeadOf(stage);
        int channel;
        if (lead >= 0)
        {
            int leadX = PlaceLead(lead, x, middle, joined);
            GridPoint bar = new GridPoint(leadX + 1, middle);
            _grid.AddLine(lead, new GridPoint(leadX, middle), bar);
            _grid.AddLine(lead, bar with { Y = middle - (DeviceHeight / 2) }, bar with { Y = middle + (DeviceHeight / 2) });
            channel = bar.X + GateReach;
        }
        else
        {
            channel = x + Math.Max(LeftOf(stage.PullUp), LeftOf(stage.PullDown));
        }
        int right = channel + Math.Max(RightOf(stage.PullUp), RightOf(stage.PullDown));
        if (stage.PullUp is not null)
        {
            Draw(stage.PullUp, channel, railTop, middle, true, lead < 0);
        }
        if (stage.PullDown is not null)
        {
            Draw(stage.PullDown, channel, middle, railBottom, false, lead < 0);
        }
        int outputStart = stage.PullUp is null && stage.PullDown is null ? int.MaxValue : channel;
        if (stage.Middle is not null)
        {
            int column = right + 1 + LeftOf(stage.Middle);
            int rail = middle - HeightOf(stage.Middle) - 1;
            Draw(stage.Middle, column, rail, middle, true, true);
            right = column + RightOf(stage.Middle);
            AddRail(TransistorCircuit.RailZero, column - 1, Math.Max(right - NameRoom, column) + 1, rail);
            outputStart = Math.Min(outputStart, column);
        }
        GridPoint end = new GridPoint(right + 1, middle);
        _grid.AddLine(stage.Output, new GridPoint(outputStart, middle), end);
        return end;
    }

    /// <summary>Brings a node to the left side of a stage: from the stage before, from a cell pin, or by name.</summary>
    /// <returns>X where the wire can go on.</returns>
    private int PlaceLead(int node, int x, int y, GridPoint? joined)
    {
        if (joined is GridPoint end)
        {
            _grid.AddLine(node, end, new GridPoint(x + 1, y));
            return x + 1;
        }
        if (_circuit.Nodes[node].Kind == CircuitNodeKind.Input && x == PinRoom && !_pins.Any((SchematicPin p) => p.Node == node))
        {
            AddCellPin(node, new GridPoint(0, y), true);
            _grid.AddLine(node, new GridPoint(0, y), new GridPoint(x, y));
            return x;
        }
        GridPoint at = new GridPoint(x + Schematic.TextWidth(_circuit.Nodes[node].Name), y);
        AddLabel(node, at, LabelSide.Left);
        return at.X;
    }

    private GridPoint PlacePass(PassStage stage, int x, int middle, GridPoint? joined)
    {
        int firstRow = middle - ((stage.Rows.Count - 1) * RowPitch / 2);
        int[] leads = new int[stage.Rows.Count];
        for (int r = 0; r < leads.Length; r++)
        {
            int y = firstRow + (r * RowPitch);
            leads[r] = PlaceLead(stage.Rows[r].From, x, y, y == middle ? joined : null);
        }
        int left = leads.Max() + 1;
        int join = left;
        for (int column = 0; column < stage.Rows.Max((PassRow r) => r.Gates.Count); column++)
        {
            int width = Math.Max(DeviceHeight, stage.Rows.Where((PassRow r) => r.Gates.Count > column)
                .SelectMany((PassRow r) => new[] { r.Gates[column].NDevice, r.Gates[column].PDevice })
                .Where((int? d) => d.HasValue)
                .Max((int? d) => Schematic.TextWidth(GateName(d!.Value)) + 2));
            int center = left + (width / 2);
            for (int r = 0; r < stage.Rows.Count; r++)
            {
                if (stage.Rows[r].Gates.Count <= column)
                {
                    continue;
                }
                PassGate gate = stage.Rows[r].Gates[column];
                int y = firstRow + (r * RowPitch);
                int wireStart = column == 0 ? leads[r] : join;
                _grid.AddLine(gate.Left, new GridPoint(wireStart, y), new GridPoint(center - 2, y));
                DrawPassGate(gate, center, y);
            }
            join = center + 2;
            left += width + 1;
        }
        for (int r = 0; r < stage.Rows.Count; r++)
        {
            // Rows with fewer gates end further left.
            int y = firstRow + (r * RowPitch);
            int last = _devices[stage.Rows[r].Gates[^1].NDevice ?? stage.Rows[r].Gates[^1].PDevice!.Value]!.Center.X + 2;
            _grid.AddLine(stage.Output, new GridPoint(last, y), new GridPoint(left, y));
        }
        join = left;
        _grid.AddLine(stage.Output, new GridPoint(join, firstRow), new GridPoint(join, firstRow + ((stage.Rows.Count - 1) * RowPitch)));
        int end = join + 1;
        if (stage.TieDevice is int tie)
        {
            Transistor device = _circuit.Devices[tie];
            int channel = join + 1 + LeftOf(new DeviceSwitch(tie));
            bool above = device.Source == TransistorCircuit.RailPlus;
            int rail = above ? middle - DeviceHeight - 1 : middle + DeviceHeight + 1;
            Draw(new DeviceSwitch(tie), channel, above ? rail : middle, above ? middle : rail, above, true, true);
            AddRail(device.Source, channel - 1, channel + 1, rail, !above);
            end = Math.Max(end, channel + NameRoom + 1);
        }
        _grid.AddLine(stage.Output, new GridPoint(join, middle), new GridPoint(end, middle));
        return new GridPoint(end, middle);
    }

    private void DrawPassGate(PassGate gate, int center, int y)
    {
        if (gate.PDevice is int p)
        {
            GridPoint at = new GridPoint(center, y - 2);
            SetDevice(p, at, DeviceFacing.GateUp, at with { Y = at.Y - GateReach }, at with { X = center + 2 }, at with { X = center - 2 });
            AddLabel(_circuit.Devices[p].Gate, at with { Y = at.Y - GateReach }, LabelSide.Above, KeepsPassLabel(p));
            _grid.AddLine(gate.Left, at with { X = center - 2 }, new GridPoint(center - 2, y));
            _grid.AddLine(gate.Right, at with { X = center + 2 }, new GridPoint(center + 2, y));
        }
        if (gate.NDevice is int n)
        {
            GridPoint at = new GridPoint(center, y + 2);
            SetDevice(n, at, DeviceFacing.GateDown, at with { Y = at.Y + GateReach }, at with { X = center + 2 }, at with { X = center - 2 });
            AddLabel(_circuit.Devices[n].Gate, at with { Y = at.Y + GateReach }, LabelSide.Below, KeepsPassLabel(n));
            _grid.AddLine(gate.Left, at with { X = center - 2 }, new GridPoint(center - 2, y));
            _grid.AddLine(gate.Right, at with { X = center + 2 }, new GridPoint(center + 2, y));
        }
    }

    /// <summary>In small cells everything that can be wired is wired.</summary>
    private bool IsSmall => _circuit.Devices.Count <= 8;

    private bool KeepsPassLabel(int device)
    {
        return !IsSmall && _circuit.Nodes[_circuit.Devices[device].Gate].Kind != CircuitNodeKind.Input;
    }

    private string GateName(int device)
    {
        return _circuit.Nodes[_circuit.Devices[device].Gate].Name;
    }

    /// <summary>Room a network needs to the left of its first channel.</summary>
    private int LeftOf(SwitchNetwork? network)
    {
        return network switch
        {
            DeviceSwitch leaf => GateReach + Schematic.TextWidth(GateName(leaf.Device)),
            SeriesSwitch series => series.Parts.Max(LeftOf),
            ParallelSwitch parallel => LeftOf(parallel.Parts[0]),
            _ => 0,
        };
    }

    private int RightOf(SwitchNetwork? network)
    {
        switch (network)
        {
            case SeriesSwitch series:
                return series.Parts.Max(RightOf);
            case ParallelSwitch parallel:
                return OffsetsOf(parallel)[^1] + RightOf(parallel.Parts[^1]);
            default:
                return network is null ? 0 : NameRoom;
        }
    }

    /// <summary>X of each parallel branch, relative to the first.</summary>
    private int[] OffsetsOf(ParallelSwitch parallel)
    {
        int[] offsets = new int[parallel.Parts.Count];
        for (int i = 1; i < offsets.Length; i++)
        {
            offsets[i] = offsets[i - 1] + RightOf(parallel.Parts[i - 1]) + 1 + LeftOf(parallel.Parts[i]);
        }
        return offsets;
    }

    private int TopNode(SwitchNetwork network, bool railOnTop)
    {
        return network switch
        {
            DeviceSwitch leaf => railOnTop ? _circuit.Devices[leaf.Device].Source : _circuit.Devices[leaf.Device].Drain,
            SeriesSwitch series => TopNode(series.Parts[0], railOnTop),
            ParallelSwitch parallel => TopNode(parallel.Parts[0], railOnTop),
            _ => throw new InvalidOperationException(),
        };
    }

    private int BottomNode(SwitchNetwork network, bool railOnTop)
    {
        return network switch
        {
            DeviceSwitch leaf => railOnTop ? _circuit.Devices[leaf.Device].Drain : _circuit.Devices[leaf.Device].Source,
            SeriesSwitch series => BottomNode(series.Parts[^1], railOnTop),
            ParallelSwitch parallel => BottomNode(parallel.Parts[0], railOnTop),
            _ => throw new InvalidOperationException(),
        };
    }

    /// <summary>Draws a network between two heights. Spare length becomes wire on the side of the rail.</summary>
    private void Draw(SwitchNetwork network, int x, int top, int bottom, bool railOnTop, bool withLabels, bool isTie = false)
    {
        switch (network)
        {
            case DeviceSwitch leaf:
            {
                int upper = railOnTop ? bottom - DeviceHeight : top;
                GridPoint first = new GridPoint(x, upper);
                GridPoint second = new GridPoint(x, upper + DeviceHeight);
                _grid.AddLine(TopNode(leaf, railOnTop), new GridPoint(x, top), first);
                _grid.AddLine(BottomNode(leaf, railOnTop), second, new GridPoint(x, bottom));
                GridPoint gate = new GridPoint(x - GateReach, upper + 2);
                SetDevice(leaf.Device, new GridPoint(x, upper + 2), DeviceFacing.GateLeft, gate, railOnTop ? second : first, railOnTop ? first : second);
                if (withLabels)
                {
                    AddLabel(_circuit.Devices[leaf.Device].Gate, gate, LabelSide.Left, !IsSmall && !isTie);
                }
                break;
            }
            case SeriesSwitch series:
            {
                int spare = bottom - top - HeightOf(series);
                int y = top;
                for (int i = 0; i < series.Parts.Count; i++)
                {
                    int height = HeightOf(series.Parts[i]);
                    if (i == (railOnTop ? 0 : series.Parts.Count - 1))
                    {
                        height += spare;
                    }
                    Draw(series.Parts[i], x, y, y + height, railOnTop, withLabels);
                    y += height;
                }
                break;
            }
            case ParallelSwitch parallel:
            {
                int[] offsets = OffsetsOf(parallel);
                for (int i = 0; i < offsets.Length; i++)
                {
                    Draw(parallel.Parts[i], x + offsets[i], top, bottom, railOnTop, withLabels);
                }
                int topNode = TopNode(parallel, railOnTop);
                int bottomNode = BottomNode(parallel, railOnTop);
                if (_circuit.Nodes[topNode].Kind != CircuitNodeKind.Rail)
                {
                    _grid.AddLine(topNode, new GridPoint(x, top), new GridPoint(x + offsets[^1], top));
                }
                if (_circuit.Nodes[bottomNode].Kind != CircuitNodeKind.Rail)
                {
                    _grid.AddLine(bottomNode, new GridPoint(x, bottom), new GridPoint(x + offsets[^1], bottom));
                }
                break;
            }
        }
    }

    private void SetDevice(int device, GridPoint center, DeviceFacing facing, GridPoint gate, GridPoint drain, GridPoint source)
    {
        Transistor transistor = _circuit.Devices[device];
        _devices[device] = new PlacedDevice(device, center, facing, gate, drain, source, facing switch
        {
            DeviceFacing.GateLeft => center,
            DeviceFacing.GateUp => center with { Y = center.Y + 1 },
            _ => center with { Y = center.Y - 1 },
        });
        foreach ((int node, GridPoint at) in new[] { (transistor.Gate, gate), (transistor.Drain, drain), (transistor.Source, source) })
        {
            _grid.AddPin(node, at);
            _deviceEnds[at] = _deviceEnds.GetValueOrDefault(at) + 1;
        }
        foreach (GridPoint point in BodyOf(facing, center))
        {
            _grid.Block(point);
        }
    }

    /// <summary>Points covered by the symbol and its name.</summary>
    internal static IEnumerable<GridPoint> BodyOf(DeviceFacing facing, GridPoint center)
    {
        for (int across = 0; across < GateReach; across++)
        {
            for (int along = -1; along <= 1; along++)
            {
                yield return facing switch
                {
                    DeviceFacing.GateLeft => new GridPoint(center.X - across, center.Y + along),
                    DeviceFacing.GateUp => new GridPoint(center.X + along, center.Y - across),
                    _ => new GridPoint(center.X + along, center.Y + across),
                };
            }
        }
        if (facing == DeviceFacing.GateLeft)
        {
            yield return new GridPoint(center.X + 1, center.Y);
            yield return new GridPoint(center.X + 2, center.Y);
        }
        else
        {
            int inside = facing == DeviceFacing.GateUp ? 1 : -1;
            for (int along = -1; along <= 1; along++)
            {
                yield return new GridPoint(center.X + along, center.Y + inside);
            }
        }
    }

    private void AddRail(int node, int from, int to, int y, bool nameBelow = false)
    {
        _rails.Add(new SchematicRail(node, from, to, y, nameBelow));
        for (int x = from; x <= to; x++)
        {
            _grid.Block(new GridPoint(x, y));
        }
        for (int x = 0; x < Schematic.TextWidth(_circuit.Nodes[node].Name); x++)
        {
            _grid.Block(new GridPoint(from + x, nameBelow ? y + 1 : y - 1));
        }
    }

    private void AddCellPin(int node, GridPoint at, bool isInput)
    {
        _pins.Add(new SchematicPin(node, at, isInput));
        _grid.AddPin(node, at);
    }

    private void AddLabel(int node, GridPoint at, LabelSide side, bool isFixed = false)
    {
        Label label = new Label { Node = node, At = at, Side = side, Text = _circuit.Nodes[node].Name, Fixed = isFixed };
        _labels.Add(label);
        _grid.AddPin(node, at);
        foreach (GridPoint point in label.Area())
        {
            _grid.Block(point);
        }
    }

    private void RemoveLabel(Label label)
    {
        _labels.Remove(label);
        _grid.RemovePin(label.At);
        foreach (GridPoint point in label.Area())
        {
            _grid.Unblock(point);
        }
    }

    /// <summary>Inputs that do not feed the first stage directly get their pin at the height of the leftmost gate they drive.</summary>
    private void PlaceRemainingInputs()
    {
        foreach (int input in _circuit.Inputs.Where((int n) => !_pins.Any((SchematicPin p) => p.Node == n)))
        {
            int y = _devices.Where((PlacedDevice? d) => _circuit.Devices[d!.Device].Gate == input).OrderBy((PlacedDevice? d) => d!.Gate.X).ThenBy((PlacedDevice? d) => d!.Gate.Y)
                .Select((PlacedDevice? d) => d!.Gate.Y).DefaultIfEmpty(0).First();
            while (_pins.Any((SchematicPin p) => p.IsInput && Math.Abs(p.At.Y - y) < 2))
            {
                y++;
            }
            AddCellPin(input, new GridPoint(0, y), true);
        }
    }

    private void ReplaceLabelsByWires()
    {
        int maxCost = IsSmall ? 120 : 70;
        (GridPoint Min, GridPoint Max) bounds = Bounds();
        bounds = (new GridPoint(0, bounds.Min.Y - 2), new GridPoint(bounds.Max.X, bounds.Max.Y + 2));
        int[] nodes = _circuit.Nodes.Where((CircuitNode n) => n.Kind is not (CircuitNodeKind.Rail or CircuitNodeKind.Stack)).Select((CircuitNode n) => n.Id).ToArray();
        // Cheap connections first, so that long ones have to go around them and not the other way round.
        foreach (int limit in new[] { maxCost / 4, maxCost / 2, maxCost })
        {
            foreach (int node in nodes)
            {
                bool again = true;
                while (again)
                {
                    again = false;
                    List<HashSet<GridPoint>> pieces = _grid.Pieces(node).Where((HashSet<GridPoint> p) => !_labels.Any((Label l) => l.Fixed && p.Contains(l.At))).ToList();
                    foreach (HashSet<GridPoint> piece in pieces.Count > 1 ? pieces : [])
                    {
                        HashSet<GridPoint> others = pieces.Where((HashSet<GridPoint> p) => p != piece).SelectMany((HashSet<GridPoint> p) => p).ToHashSet();
                        Label[] own = _labels.Where((Label l) => piece.Contains(l.At)).ToArray();
                        foreach (Label label in own)
                        {
                            RemoveLabel(label);
                        }
                        IReadOnlyList<GridPoint>? path = _grid.Route(node, piece, others, bounds, _maxCrossings, limit);
                        if (path is null)
                        {
                            foreach (Label label in own)
                            {
                                AddLabel(label.Node, label.At, label.Side, label.Fixed);
                            }
                            continue;
                        }
                        for (int i = 1; i < path.Count; i++)
                        {
                            _grid.AddLine(node, path[i - 1], path[i]);
                        }
                        again = true;
                        break;
                    }
                }
            }
        }
    }

    /// <summary>Every separate piece of a node keeps exactly one name; a node in one piece needs none.</summary>
    private void TidyLabels()
    {
        foreach (CircuitNode node in _circuit.Nodes.Where((CircuitNode n) => n.Kind is not (CircuitNodeKind.Rail or CircuitNodeKind.Stack)))
        {
            List<HashSet<GridPoint>> pieces = _grid.Pieces(node.Id);
            foreach (HashSet<GridPoint> piece in pieces)
            {
                bool hasPin = _pins.Any((SchematicPin p) => p.Node == node.Id && piece.Contains(p.At));
                Label[] labels = _labels.Where((Label l) => l.Node == node.Id && piece.Contains(l.At)).ToArray();
                bool needsName = pieces.Count > 1 && !hasPin;
                foreach (Label label in needsName ? labels.Skip(1) : labels)
                {
                    RemoveLabel(label);
                }
                if (needsName && labels.Length == 0)
                {
                    AddNameTo(node, piece);
                }
            }
            _grid.Prune(node.Id);
        }
    }

    private void AddNameTo(CircuitNode node, HashSet<GridPoint> piece)
    {
        foreach (GridPoint point in piece.OrderBy((GridPoint p) => p.Y).ThenBy((GridPoint p) => p.X))
        {
            foreach (LabelSide side in new[] { LabelSide.Above, LabelSide.Below, LabelSide.Right, LabelSide.Left })
            {
                Label label = new Label { Node = node.Id, At = point, Side = side, Text = node.Name };
                if (label.Area().All(_grid.IsFree))
                {
                    AddLabel(node.Id, point, side);
                    return;
                }
            }
        }
        throw new InvalidOperationException($"{_circuit.CellName}: there is no room for the name {node.Name}.");
    }

    private (GridPoint Min, GridPoint Max) Bounds()
    {
        List<GridPoint> points = _circuit.Nodes.SelectMany((CircuitNode n) => _grid.PointsOf(n.Id)).ToList();
        points.AddRange(_labels.SelectMany((Label l) => l.Area()));
        points.AddRange(_rails.SelectMany((SchematicRail r) => new[] { new GridPoint(r.X1, r.Y), new GridPoint(r.X2, r.Y) }));
        return (new GridPoint(points.Min((GridPoint p) => p.X), points.Min((GridPoint p) => p.Y)), new GridPoint(points.Max((GridPoint p) => p.X), points.Max((GridPoint p) => p.Y)));
    }

    private Schematic Export()
    {
        (GridPoint min, GridPoint max) = Bounds();
        int nameLeft = _pins.Where((SchematicPin p) => p.IsInput).Max((SchematicPin p) => Schematic.TextWidth(_circuit.Nodes[p.Node].Name));
        int nameRight = Schematic.TextWidth(_circuit.Nodes[_circuit.Output].Name);
        int dx = 2 + nameLeft - min.X;
        int dy = 2 - min.Y;
        GridPoint Shift(GridPoint p)
        {
            return new GridPoint(p.X + dx, p.Y + dy);
        }

        List<SchematicWire> wires = new List<SchematicWire>();
        List<SchematicDot> dots = new List<SchematicDot>();
        foreach (CircuitNode node in _circuit.Nodes)
        {
            wires.AddRange(_grid.Polylines(node.Id).Select((IReadOnlyList<GridPoint> line) => new SchematicWire(node.Id, line.Select(Shift).ToArray())));
            if (node.Kind != CircuitNodeKind.Rail)
            {
                dots.AddRange(_grid.PointsOf(node.Id)
                    .Where((GridPoint p) => _grid.Degree(node.Id, p) + _deviceEnds.GetValueOrDefault(p) >= 3)
                    .Select((GridPoint p) => new SchematicDot(node.Id, Shift(p))));
            }
        }
        return new Schematic(
            _circuit,
            max.X - min.X + 4 + nameLeft + nameRight,
            max.Y - min.Y + 4,
            _devices.Select((PlacedDevice? d) => d! with { Center = Shift(d.Center), Gate = Shift(d.Gate), Drain = Shift(d.Drain), Source = Shift(d.Source), NameAt = Shift(d.NameAt) }).ToArray(),
            wires,
            _rails.Select((SchematicRail r) => new SchematicRail(r.Node, r.X1 + dx, r.X2 + dx, r.Y + dy, r.NameBelow)).ToArray(),
            dots,
            _pins.Select((SchematicPin p) => p with { At = Shift(p.At) }).ToArray(),
            _labels.Select((Label l) => new SchematicLabel(l.Node, Shift(l.At), l.Side, l.Text)).ToArray(),
            _circuit.Devices.GroupBy((Transistor t) => (t.Stage, t.Group)).Select((IGrouping<(int Stage, string Group), Transistor> g) =>
            {
                GridPoint[] area = g.SelectMany((Transistor t) => BodyOf(_devices[t.Id]!.Facing, _devices[t.Id]!.Center).Concat([_devices[t.Id]!.Gate, _devices[t.Id]!.Drain, _devices[t.Id]!.Source])).Select(Shift).ToArray();
                return new SchematicBlock(g.Key.Group, area.Min((GridPoint p) => p.X), area.Min((GridPoint p) => p.Y), area.Max((GridPoint p) => p.X), area.Max((GridPoint p) => p.Y));
            }).ToArray());
    }
}
