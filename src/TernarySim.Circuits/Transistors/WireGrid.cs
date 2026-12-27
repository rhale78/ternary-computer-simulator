namespace TernarySim.Circuits.Transistors;

/// <summary>
/// Wires as unit edges between grid points. Two nodes may share a point only where one passes straight across the other.
/// </summary>
internal sealed class WireGrid
{
    private static readonly (int X, int Y)[] Directions = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    /// <summary>Owner of the edge that leaves a point to the right (0) or downwards (1).</summary>
    private readonly Dictionary<(GridPoint At, int Axis), int> _edges = new();
    private readonly Dictionary<GridPoint, (int Node, int Count)> _pins = new();
    private readonly Dictionary<GridPoint, int> _blocked = new();

    public void Block(GridPoint point)
    {
        _blocked[point] = _blocked.GetValueOrDefault(point) + 1;
    }

    public void Unblock(GridPoint point)
    {
        int count = _blocked[point] - 1;
        if (count == 0)
        {
            _blocked.Remove(point);
        }
        else
        {
            _blocked[point] = count;
        }
    }

    public bool IsFree(GridPoint point)
    {
        return !_blocked.ContainsKey(point) && !_pins.ContainsKey(point) && !Enumerable.Range(0, 4).Any((int d) => EdgeOwner(point, d) >= 0);
    }

    /// <summary>Marks a point where a device, label or cell pin attaches to a node.</summary>
    public void AddPin(int node, GridPoint point)
    {
        if (_pins.TryGetValue(point, out (int Node, int Count) pin) && pin.Node != node)
        {
            throw new InvalidOperationException($"Nodes {pin.Node} and {node} meet at {point}.");
        }
        _pins[point] = (node, pin.Count + 1);
    }

    public void RemovePin(GridPoint point)
    {
        (int node, int count) = _pins[point];
        if (count == 1)
        {
            _pins.Remove(point);
        }
        else
        {
            _pins[point] = (node, count - 1);
        }
    }

    public void AddLine(int node, GridPoint from, GridPoint to)
    {
        int dx = Math.Sign(to.X - from.X);
        int dy = Math.Sign(to.Y - from.Y);
        if (dx != 0 && dy != 0)
        {
            throw new ArgumentException("Wires are horizontal or vertical.");
        }
        int direction = Array.IndexOf(Directions, (dx, dy));
        for (GridPoint at = from; at != to; at = new GridPoint(at.X + dx, at.Y + dy))
        {
            int owner = EdgeOwner(at, direction);
            if (owner >= 0 && owner != node)
            {
                throw new InvalidOperationException($"Nodes {owner} and {node} share the wire at {at}.");
            }
            _edges[KeyOf(at, direction)] = node;
        }
    }

    public int Degree(int node, GridPoint at)
    {
        int degree = 0;
        for (int d = 0; d < 4; d++)
        {
            degree += EdgeOwner(at, d) == node ? 1 : 0;
        }
        return degree;
    }

    public int PinCount(GridPoint at)
    {
        return _pins.TryGetValue(at, out (int Node, int Count) pin) ? pin.Count : 0;
    }

    /// <summary>The connected pieces of a node, as sets of points.</summary>
    public List<HashSet<GridPoint>> Pieces(int node)
    {
        List<HashSet<GridPoint>> pieces = new List<HashSet<GridPoint>>();
        HashSet<GridPoint> seen = new HashSet<GridPoint>();
        foreach (GridPoint start in PointsOf(node))
        {
            if (!seen.Add(start))
            {
                continue;
            }
            HashSet<GridPoint> piece = [start];
            Queue<GridPoint> pending = new Queue<GridPoint>([start]);
            while (pending.TryDequeue(out GridPoint at))
            {
                for (int d = 0; d < 4; d++)
                {
                    GridPoint next = Move(at, d);
                    if (EdgeOwner(at, d) == node && seen.Add(next))
                    {
                        piece.Add(next);
                        pending.Enqueue(next);
                    }
                }
            }
            pieces.Add(piece);
        }
        return pieces;
    }

    /// <summary>Removes wire ends that lead to no pin.</summary>
    public void Prune(int node)
    {
        bool again = true;
        while (again)
        {
            again = false;
            foreach (GridPoint point in PointsOf(node).ToArray())
            {
                if (PinCount(point) == 0 && Degree(node, point) == 1)
                {
                    _edges.Remove(KeyOf(point, Enumerable.Range(0, 4).First((int d) => EdgeOwner(point, d) == node)));
                    again = true;
                }
            }
        }
    }

    /// <summary>Polylines between junctions, pins and ends.</summary>
    public List<IReadOnlyList<GridPoint>> Polylines(int node)
    {
        List<IReadOnlyList<GridPoint>> lines = new List<IReadOnlyList<GridPoint>>();
        HashSet<(GridPoint, int)> used = new HashSet<(GridPoint, int)>();
        foreach (GridPoint start in PointsOf(node).Where((GridPoint p) => IsStop(node, p)).OrderBy((GridPoint p) => p.X).ThenBy((GridPoint p) => p.Y))
        {
            for (int d = 0; d < 4; d++)
            {
                if (EdgeOwner(start, d) != node || used.Contains(KeyOf(start, d)))
                {
                    continue;
                }
                List<GridPoint> points = [start];
                GridPoint at = start;
                int direction = d;
                while (true)
                {
                    used.Add(KeyOf(at, direction));
                    at = Move(at, direction);
                    if (IsStop(node, at))
                    {
                        break;
                    }
                    int next = Enumerable.Range(0, 4).First((int n) => EdgeOwner(at, n) == node && !used.Contains(KeyOf(at, n)));
                    if (next != direction)
                    {
                        points.Add(at);
                        direction = next;
                    }
                }
                points.Add(at);
                lines.Add(points);
            }
        }
        return lines;
    }

    public IEnumerable<GridPoint> PointsOf(int node)
    {
        return _edges.Where((KeyValuePair<(GridPoint At, int Axis), int> e) => e.Value == node)
            .SelectMany((KeyValuePair<(GridPoint At, int Axis), int> e) => new[] { e.Key.At, Move(e.Key.At, e.Key.Axis) })
            .Concat(_pins.Where((KeyValuePair<GridPoint, (int Node, int Count)> p) => p.Value.Node == node).Select((KeyValuePair<GridPoint, (int Node, int Count)> p) => p.Key))
            .Distinct();
    }

    /// <summary>
    /// Looks for a wire from one piece of a node to any other piece. Short, straight ways with few crossings win; null when
    /// nothing stays below the limits.
    /// </summary>
    public IReadOnlyList<GridPoint>? Route(int node, HashSet<GridPoint> start, HashSet<GridPoint> goals, (GridPoint Min, GridPoint Max) bounds, int maxCrossings, int maxCost)
    {
        const int bendCost = 4;
        const int crossingCost = 8;
        const int crowdCost = 1;
        Dictionary<(GridPoint At, int Direction, int Crossings), int> best = new();
        Dictionary<(GridPoint At, int Direction, int Crossings), (GridPoint At, int Direction, int Crossings)> from = new();
        PriorityQueue<(GridPoint At, int Direction, int Crossings), int> queue = new();
        foreach (GridPoint point in start.Where((GridPoint p) => !IsForeign(node, p)))
        {
            for (int d = 0; d < 4; d++)
            {
                best[(point, d, 0)] = 0;
                queue.Enqueue((point, d, 0), 0);
            }
        }
        while (queue.TryDequeue(out (GridPoint At, int Direction, int Crossings) state, out int cost))
        {
            if (cost > best[state])
            {
                continue;
            }
            if (goals.Contains(state.At))
            {
                List<GridPoint> path = [state.At];
                while (from.TryGetValue(state, out (GridPoint At, int Direction, int Crossings) previous))
                {
                    state = previous;
                    path.Add(state.At);
                }
                path.Reverse();
                return path;
            }
            bool isStart = start.Contains(state.At);
            bool crossing = !isStart && IsForeign(node, state.At);
            for (int d = 0; d < 4; d++)
            {
                bool turn = d != state.Direction;
                if ((turn && (crossing || isStart)) || d == ((state.Direction + 2) & 3) || EdgeOwner(state.At, d) >= 0)
                {
                    continue;
                }
                GridPoint next = Move(state.At, d);
                if (next.X < bounds.Min.X || next.Y < bounds.Min.Y || next.X > bounds.Max.X || next.Y > bounds.Max.Y || start.Contains(next) || _blocked.ContainsKey(next))
                {
                    continue;
                }
                int crossings = state.Crossings;
                int nextCost = cost + 1 + (turn ? bendCost : 0);
                if (IsForeign(node, next))
                {
                    if (goals.Contains(next) || !CanCross(next, d) || ++crossings > maxCrossings)
                    {
                        continue;
                    }
                    nextCost += crossingCost;
                }
                else if (!goals.Contains(next) && (IsWireAlong(Move(next, (d + 1) & 3), d) || IsWireAlong(Move(next, (d + 3) & 3), d)))
                {
                    nextCost += crowdCost;
                }
                if (nextCost > maxCost)
                {
                    continue;
                }
                (GridPoint At, int Direction, int Crossings) target = (next, d, crossings);
                if (!best.TryGetValue(target, out int known) || nextCost < known)
                {
                    best[target] = nextCost;
                    from[target] = state;
                    queue.Enqueue(target, nextCost);
                }
            }
        }
        return null;
    }

    private bool IsStop(int node, GridPoint at)
    {
        return PinCount(at) > 0 && _pins[at].Node == node || Degree(node, at) != 2;
    }

    private bool IsForeign(int node, GridPoint at)
    {
        if (_pins.TryGetValue(at, out (int Node, int Count) pin) && pin.Node != node)
        {
            return true;
        }
        for (int d = 0; d < 4; d++)
        {
            int owner = EdgeOwner(at, d);
            if (owner >= 0 && owner != node)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>True if the point holds exactly one wire, which runs straight and at a right angle to the direction.</summary>
    private bool CanCross(GridPoint at, int direction)
    {
        int side = (direction + 1) & 3;
        int a = EdgeOwner(at, side);
        int b = EdgeOwner(at, (side + 2) & 3);
        return !_pins.ContainsKey(at) && a >= 0 && a == b && EdgeOwner(at, direction) < 0 && EdgeOwner(at, (direction + 2) & 3) < 0;
    }

    private bool IsWireAlong(GridPoint at, int direction)
    {
        return EdgeOwner(at, direction) >= 0 || EdgeOwner(at, (direction + 2) & 3) >= 0;
    }

    private int EdgeOwner(GridPoint at, int direction)
    {
        return _edges.TryGetValue(KeyOf(at, direction), out int node) ? node : -1;
    }

    private static GridPoint Move(GridPoint at, int direction)
    {
        return new GridPoint(at.X + Directions[direction].X, at.Y + Directions[direction].Y);
    }

    private static (GridPoint At, int Axis) KeyOf(GridPoint at, int direction)
    {
        return direction < 2 ? (at, direction) : (Move(at, direction), direction - 2);
    }
}
