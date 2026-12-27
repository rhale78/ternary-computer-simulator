namespace TernarySim.Circuits.Transistors;

/// <summary>
/// Turns a truth table into three switch networks: P devices to +5 V where the result is +, devices to 0 V where it is 0,
/// and N devices to -5 V where it is -.
/// </summary>
/// <remarks>
/// Four conditions on an input need one device each: x is -, x is - or 0, x is +, x is 0 or +. "x is 0" is two of them in
/// series. Which wire switches the device depends on the rail. Next to an outer rail two of the four can use the input
/// itself, because the threshold classes separate the levels there; all others use NTI(x) or PTI(x), which are shared by
/// the three networks. In the middle network both device types pass 0 V fully, so N and P can be mixed and no further
/// inverters are needed.
///
/// A device that the input itself switches has only 2.5 V to spare. It stays open as long as its own end is at the rail; above
/// another device that end moves away from the rail, and the channel closes almost completely. So on every path such a device
/// is only allowed right at the rail. The others use a decoder, with an inverter behind it where the rail needs the opposite.
/// </remarks>
internal static class NetworkSynthesizer
{
    /// <summary>Bit 0: x is -; bit 1: x is 0; bit 2: x is +.</summary>
    private const int IsMinus = 1;
    private const int NotPlus = 3;
    private const int IsPlus = 4;
    private const int NotMinus = 6;

    private static readonly int[] Conditions = [IsMinus, NotPlus, IsPlus, NotMinus];

    private enum Rail
    {
        Up,
        Middle,
        Down,
    }

    /// <summary>Which decoders an input has. The inverted ones stand behind the plain ones.</summary>
    private readonly record struct Decoders(bool Nti, bool Pti, bool NotNti, bool NotPti)
    {
        public int Devices => 2 * ((Nti ? 1 : 0) + (Pti ? 1 : 0) + (NotNti ? 1 : 0) + (NotPti ? 1 : 0));

        /// <summary>An inverter needs something to invert.</summary>
        public bool IsPossible => (Nti || !NotNti) && (Pti || !NotPti);
    }

    /// <summary>Decoders per input take this many bits of a mask.</summary>
    private const int DecoderBits = 4;

    /// <summary>A formula over conditions. Costs one device per leaf.</summary>
    private abstract record Formula;

    /// <param name="Direct">The input itself switches the device, so it has to be next to an outer rail.</param>
    private sealed record Leaf(int Input, int Condition, bool Direct) : Formula;

    /// <summary>Parts in series, from the output to the rail. Only the last one may contain direct devices.</summary>
    private sealed record All(Formula[] Parts) : Formula;

    private sealed record AnyOf(Formula[] Parts) : Formula;

    public static TransistorCircuit Build(GateDef gate)
    {
        int inputCount = gate.InputNames.Count;
        Formula?[] best = [];
        int bestCost = int.MaxValue;
        int bestMask = 0;
        for (int mask = 0; mask < 1 << (DecoderBits * inputCount); mask++)
        {
            Decoders[] decoders = Enumerable.Range(0, inputCount).Select((int i) => DecodersOf(mask, i)).ToArray();
            // Only the exact search for one or two inputs knows how to use inverted decoders.
            if (!decoders.All((Decoders d) => d.IsPossible && (inputCount <= 2 || !(d.NotNti || d.NotPti))))
            {
                continue;
            }
            int cost = decoders.Sum((Decoders d) => d.Devices) * CostPerDevice;
            Formula?[] candidate = new Formula?[3];
            foreach (Rail rail in Enum.GetValues<Rail>())
            {
                bool[] on = gate.Table.Select((byte level) => level == RailLevel(rail)).ToArray();
                if (!on.Contains(true))
                {
                    continue;
                }
                candidate[(int)rail] = inputCount <= 2
                    ? SmallNetworks.Find(rail, inputCount, mask, on, out int networkCost)
                    : Cover(on, inputCount, rail, mask, out networkCost);
                cost = candidate[(int)rail] is null ? int.MaxValue : cost + networkCost;
                if (cost >= bestCost)
                {
                    cost = int.MaxValue;
                    break;
                }
            }
            if (cost < bestCost)
            {
                (best, bestCost, bestMask) = (candidate, cost, mask);
            }
        }
        return Realise(gate, best, bestMask);
    }

    /// <summary>Devices count first; among equals the network with the shorter series paths wins.</summary>
    private const int CostPerDevice = 64;

    private static byte RailLevel(Rail rail)
    {
        return rail switch
        {
            Rail.Up => Level.Plus,
            Rail.Middle => Level.Zero,
            _ => Level.Minus,
        };
    }

    private static Decoders DecodersOf(int mask, int input)
    {
        int mine = mask >> (DecoderBits * input);
        return new Decoders((mine & 1) != 0, (mine & 2) != 0, (mine & 4) != 0, (mine & 8) != 0);
    }

    /// <summary>Whether the input itself can switch a device for this condition, because the threshold classes separate the levels at this rail.</summary>
    private static bool IsOwn(Rail rail, int condition)
    {
        return rail switch
        {
            Rail.Up => condition is IsMinus or NotPlus,
            Rail.Down => condition is IsPlus or NotMinus,
            _ => false,
        };
    }

    /// <summary>Whether a condition can be had at a rail with these decoders.</summary>
    private static bool IsAvailable(Rail rail, Leaf leaf, int mask)
    {
        bool own = IsOwn(rail, leaf.Condition);
        if (leaf.Direct)
        {
            return own;
        }
        Decoders decoders = DecodersOf(mask, leaf.Input);
        return leaf.Condition is IsMinus or NotMinus
            ? own ? decoders.NotNti : decoders.Nti
            : own ? decoders.NotPti : decoders.Pti;
    }

    private static TransistorCircuit Realise(GateDef gate, Formula?[] networks, int mask)
    {
        CircuitBuilder b = new CircuitBuilder();
        int[] inputs = gate.InputNames.Select(b.Input).ToArray();
        int output = b.Output(GateDef.OutputName);
        int[] nti = new int[inputs.Length];
        int[] pti = new int[inputs.Length];
        int[] notNti = new int[inputs.Length];
        int[] notPti = new int[inputs.Length];
        for (int i = 0; i < inputs.Length; i++)
        {
            Decoders decoders = DecodersOf(mask, i);
            if (i > 0 && (decoders.Nti || decoders.Pti))
            {
                b.NextBand();
            }
            if (decoders.Nti)
            {
                nti[i] = StandardStages.Nti(b, inputs[i], gate.InputNames[i], "decode " + gate.InputNames[i]);
            }
            if (decoders.NotNti)
            {
                notNti[i] = StandardStages.Not(b, nti[i], $"NTI({gate.InputNames[i]})", "decode " + gate.InputNames[i]);
            }
            if (decoders.Pti)
            {
                pti[i] = StandardStages.Pti(b, inputs[i], gate.InputNames[i], "decode " + gate.InputNames[i]);
            }
            if (decoders.NotPti)
            {
                notPti[i] = StandardStages.Not(b, pti[i], $"PTI({gate.InputNames[i]})", "decode " + gate.InputNames[i]);
            }
        }

        LeafSpec Device(Rail rail, Leaf leaf)
        {
            int x = leaf.Input;
            string condition = gate.InputNames[x] + leaf.Condition switch
            {
                IsMinus => " is -",
                NotPlus => " is - or 0",
                IsPlus => " is +",
                _ => " is 0 or +",
            };
            return (rail, leaf.Condition) switch
            {
                (Rail.Up, IsMinus) => leaf.Direct ? SwitchSpec.PHigh(inputs[x], condition) : SwitchSpec.P(notNti[x], condition),
                (Rail.Up, NotPlus) => SwitchSpec.P(leaf.Direct ? inputs[x] : notPti[x], condition),
                (Rail.Down, IsPlus) => leaf.Direct ? SwitchSpec.NHigh(inputs[x], condition) : SwitchSpec.N(notPti[x], condition),
                (Rail.Down, NotMinus) => SwitchSpec.N(leaf.Direct ? inputs[x] : notNti[x], condition),
                (_, IsMinus) => SwitchSpec.N(nti[x], condition),
                (_, NotPlus) => SwitchSpec.N(pti[x], condition),
                (_, IsPlus) => SwitchSpec.P(pti[x], condition),
                _ => SwitchSpec.P(nti[x], condition),
            };
        }

        SwitchSpec? Network(Rail rail)
        {
            SwitchSpec Convert(Formula formula)
            {
                return formula switch
                {
                    Leaf leaf => Device(rail, leaf),
                    // From top to bottom. Direct devices go next to the rail, then single ones; wide groups next to the output.
                    All all => SwitchSpec.Series((rail == Rail.Down
                        ? all.Parts.OrderBy(HasDirect).ThenByDescending(LeafCount)
                        : all.Parts.OrderByDescending(HasDirect).ThenBy(LeafCount)).Select(Convert)),
                    AnyOf any => SwitchSpec.Parallel(any.Parts.Select(Convert)),
                    _ => throw new InvalidOperationException(),
                };
            }

            return networks[(int)rail] is Formula f ? Convert(f) : null;
        }

        if (inputs.Length > 1)
        {
            b.NextColumn();
        }
        b.Static("output", null, output, Network(Rail.Up), Network(Rail.Middle), Network(Rail.Down));
        return b.Build(gate.Name);
    }

    private static bool HasDirect(Formula formula)
    {
        return formula switch
        {
            All all => all.Parts.Any(HasDirect),
            AnyOf any => any.Parts.Any(HasDirect),
            Leaf leaf => leaf.Direct,
            _ => false,
        };
    }

    private static int LeafCount(Formula formula)
    {
        return formula switch
        {
            All all => all.Parts.Sum(LeafCount),
            AnyOf any => any.Parts.Sum(LeafCount),
            _ => 1,
        };
    }

    private static int HeightOf(Formula formula)
    {
        return formula switch
        {
            All all => all.Parts.Sum(HeightOf),
            AnyOf any => any.Parts.Max(HeightOf),
            _ => 1,
        };
    }

    private static Formula Both(IEnumerable<Formula> parts)
    {
        Formula[] flat = parts.SelectMany((Formula p) => p is All a ? a.Parts : [p]).ToArray();
        return flat.Length == 1 ? flat[0] : new All(flat);
    }

    private static Formula Either(IEnumerable<Formula> parts)
    {
        Formula[] flat = parts.SelectMany((Formula p) => p is AnyOf a ? a.Parts : [p]).ToArray();
        return flat.Length == 1 ? flat[0] : new AnyOf(flat);
    }

    /// <summary>
    /// The smallest series-parallel network for every function of one or two inputs. There are only 512 such functions,
    /// so all of them are built up from single devices in order of cost, always joining two finished ones.
    /// </summary>
    private static class SmallNetworks
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Rail Rail, int Inputs, int Mask), (Formula? Formula, int Cost)[]> Cache = new();

        public static Formula? Find(Rail rail, int inputs, int mask, bool[] on, out int cost)
        {
            (Formula? Formula, int Cost)[] all = Cache.GetOrAdd((rail, inputs, mask), Explore);
            int wanted = 0;
            for (int i = 0; i < on.Length; i++)
            {
                wanted |= on[i] ? 1 << i : 0;
            }
            (Formula? Formula, int Cost) clean = all[2 * wanted];
            (Formula? Formula, int Cost) direct = all[(2 * wanted) + 1];
            (Formula? formula, cost) = clean.Formula is null || (direct.Formula is not null && direct.Cost < clean.Cost) ? direct : clean;
            return formula;
        }

        /// <summary>Entry 2·set is the best network without direct devices, 2·set + 1 the best one that has some, all of them at the rail.</summary>
        private static (Formula? Formula, int Cost)[] Explore((Rail Rail, int Inputs, int Mask) key)
        {
            int points = key.Inputs == 1 ? 3 : 9;
            (Formula? Formula, int Cost)[] best = new (Formula? Formula, int Cost)[2 << points];
            PriorityQueue<int, int> queue = new PriorityQueue<int, int>();
            void Offer(int set, bool direct, Func<Formula> make, int devices, int height)
            {
                int entry = (2 * set) + (direct ? 1 : 0);
                int cost = (devices * CostPerDevice) + height;
                if (set != 0 && (best[entry].Formula is null || cost < best[entry].Cost))
                {
                    best[entry] = (make(), cost);
                    queue.Enqueue(entry, cost);
                }
            }

            for (int input = 0; input < key.Inputs; input++)
            {
                foreach (int condition in Conditions)
                {
                    foreach (bool direct in new[] { false, true })
                    {
                        Leaf leaf = new Leaf(input, condition, direct);
                        if (IsAvailable(key.Rail, leaf, key.Mask))
                        {
                            int set = 0;
                            for (int p = 0; p < points; p++)
                            {
                                int level = input == 0 ? p % 3 : p / 3;
                                set |= (condition >> level & 1) << p;
                            }
                            Offer(set, direct, () => leaf, 1, 1);
                        }
                    }
                }
            }
            bool[] done = new bool[best.Length];
            List<int> finished = new List<int>();
            while (queue.TryDequeue(out int entry, out int _))
            {
                if (done[entry])
                {
                    continue;
                }
                done[entry] = true;
                finished.Add(entry);
                Formula mine = best[entry].Formula!;
                bool direct = (entry & 1) != 0;
                int devices = best[entry].Cost / CostPerDevice;
                int height = best[entry].Cost % CostPerDevice;
                foreach (int other in finished)
                {
                    Formula theirs = best[other].Formula!;
                    bool otherDirect = (other & 1) != 0;
                    int total = devices + (best[other].Cost / CostPerDevice);
                    int otherHeight = best[other].Cost % CostPerDevice;
                    Offer((entry | other) >> 1, direct || otherDirect, () => Either([theirs, mine]), total, Math.Max(height, otherHeight));
                    if (!direct || !otherDirect)
                    {
                        Offer((entry & other) >> 1, direct || otherDirect, () => Both([theirs, mine]), total, height + otherHeight);
                    }
                }
            }
            return best;
        }
    }

    /// <summary>
    /// For more inputs: all largest boxes, a greedy cover, then factoring. Direct devices may be anywhere here, so such a gate
    /// is slower than it could be. No standard cell is built this way.
    /// </summary>
    private static Formula? Cover(bool[] on, int inputs, Rail rail, int mask, out int cost)
    {
        cost = int.MaxValue;
        List<(int[] Box, bool[] Points, int Devices)> boxes = new List<(int[] Box, bool[] Points, int Devices)>();
        int[] sets = [7, NotPlus, NotMinus, IsMinus, 2, IsPlus];
        int combinations = (int)Math.Pow(sets.Length, inputs);
        for (int c = 0; c < combinations; c++)
        {
            int[] box = new int[inputs];
            int rest = c;
            for (int i = 0; i < inputs; i++)
            {
                box[i] = sets[rest % sets.Length];
                rest /= sets.Length;
            }
            // Even a function that is always true needs a device: a box without conditions would leave no network at all.
            if (box.All((int s) => s == 7) || Enumerable.Range(0, inputs).Any((int i) => Split(rail, i, box[i]).Any((Leaf l) => !IsAvailable(rail, l, mask))))
            {
                continue;
            }
            bool[] points = new bool[on.Length];
            bool inside = true;
            for (int p = 0; p < on.Length && inside; p++)
            {
                int q = p;
                points[p] = true;
                for (int i = 0; i < inputs; i++, q /= 3)
                {
                    points[p] &= (box[i] >> (q % 3) & 1) != 0;
                }
                inside = !points[p] || on[p];
            }
            if (inside)
            {
                boxes.Add((box, points, Math.Max(1, box.Select((int s, int i) => Split(rail, i, s).Length).Sum())));
            }
        }
        bool[] left = (bool[])on.Clone();
        List<(int[] Box, bool[] Points, int Devices)> chosen = new List<(int[] Box, bool[] Points, int Devices)>();
        while (left.Contains(true))
        {
            (int[] Box, bool[] Points, int Devices)? pick = null;
            double bestScore = 0;
            foreach ((int[] Box, bool[] Points, int Devices) box in boxes)
            {
                double score = box.Points.Where((bool covered, int p) => covered && left[p]).Count() / (double)box.Devices;
                if (score > bestScore)
                {
                    (pick, bestScore) = (box, score);
                }
            }
            if (pick is null)
            {
                return null;
            }
            chosen.Add(pick.Value);
            for (int p = 0; p < left.Length; p++)
            {
                left[p] &= !pick.Value.Points[p];
            }
        }
        foreach ((int[] Box, bool[] Points, int Devices) box in chosen.OrderByDescending(((int[] Box, bool[] Points, int Devices) b) => b.Devices).ToArray())
        {
            bool needed = Enumerable.Range(0, on.Length).Any((int p) => box.Points[p] && !chosen.Any(((int[] Box, bool[] Points, int Devices) o) => o != box && o.Points[p]));
            if (!needed)
            {
                chosen.Remove(box);
            }
        }
        Formula formula = Factor(chosen.Select(((int[] Box, bool[] Points, int Devices) b) => b.Box.SelectMany((int s, int i) => Split(rail, i, s)).ToHashSet()).ToList());
        cost = (LeafCount(formula) * CostPerDevice) + HeightOf(formula);
        return formula;
    }

    private static Leaf[] Split(Rail rail, int input, int set)
    {
        return set switch
        {
            7 => [],
            2 => [new Leaf(input, NotPlus, IsOwn(rail, NotPlus)), new Leaf(input, NotMinus, IsOwn(rail, NotMinus))],
            _ => [new Leaf(input, set, IsOwn(rail, set))],
        };
    }

    /// <summary>Takes the condition that most products share out of the sum, again and again.</summary>
    private static Formula Factor(List<HashSet<Leaf>> products)
    {
        if (products.Count == 1)
        {
            return Both(products[0]);
        }
        IGrouping<Leaf, Leaf> common = products.SelectMany((HashSet<Leaf> p) => p).GroupBy((Leaf l) => l)
            .OrderByDescending((IGrouping<Leaf, Leaf> g) => g.Count()).First();
        if (common.Count() == 1)
        {
            return Either(products.Select((HashSet<Leaf> p) => Both(p)));
        }
        List<HashSet<Leaf>> with = products.Where((HashSet<Leaf> p) => p.Contains(common.Key)).Select((HashSet<Leaf> p) => p.Where((Leaf l) => l != common.Key).ToHashSet()).ToList();
        List<HashSet<Leaf>> without = products.Where((HashSet<Leaf> p) => !p.Contains(common.Key)).ToList();
        Formula shared = with.Any((HashSet<Leaf> p) => p.Count == 0) ? common.Key : Both([common.Key, Factor(with)]);
        return without.Count == 0 ? shared : Either([shared, Factor(without)]);
    }
}
