using TernarySim.Server.Web;

namespace TernarySim.Server.Network.Gateway;

internal enum GatewayProtocol
{
    Tcp,
    Udp,

    /// <summary>ICMP echo. It has no port.</summary>
    Ping,
}

/// <summary>
/// The word of the policy that one address may be reached. <see cref="IHostNetwork"/> opens nothing without one, and nothing but the address in it.
/// Only <see cref="GatewayPolicy"/> makes them; a test looks after that.
/// </summary>
/// <remarks>Not a record: nobody can make a copy with another address.</remarks>
internal sealed class Permit(GatewayProtocol protocol, uint address, int port, string? name)
{
    public GatewayProtocol Protocol { get; } = protocol;

    public uint Address { get; } = address;

    public int Port { get; } = port;

    /// <summary>The name the address was found with, or null.</summary>
    public string? Name { get; } = name;
}

/// <summary>Either a permit or the reason why there is none.</summary>
internal readonly record struct Verdict(Permit? Permit, string? Reason);

/// <summary>
/// Decides what programs in the machine may reach. The only place where that is decided: names before they are looked up, addresses after that,
/// and every single connection by the address it really goes to.
/// </summary>
/// <remarks>Its methods may be called from any thread.</remarks>
internal sealed class GatewayPolicy
{
    /// <summary>Addresses remembered with the names that led to them.</summary>
    public const int MostRemembered = 2048;

    private const int MaxEntries = 200;
    private const int MaxPorts = 64;
    private const int MaxPort = 65535;

    /// <summary>More addresses for one name are not used. They would not fit into the answer either.</summary>
    private const int MaxAddresses = 8;

    /// <summary>SMTP and submission. An open way to them is what programs that send unwanted mail look for.</summary>
    private static readonly int[] MailPorts = [25, 465, 587];

    /// <summary>So long after a name was looked up its addresses belong to it.</summary>
    private static readonly TimeSpan Memory = TimeSpan.FromHours(1);

    private readonly Lock _gate = new Lock();
    private readonly Func<uint, bool> _isOwnAddress;
    private readonly Func<int, bool> _isClosedPort;
    private readonly TimeProvider _time;
    private readonly Dictionary<(uint Address, string Name), DateTimeOffset> _found = new Dictionary<(uint Address, string Name), DateTimeOffset>();
    private volatile GatewayRules _rules = GatewayRules.Default;

    /// <param name="isOwnAddress">Whether an address belongs to this computer. Loopback is known without asking.</param>
    /// <param name="isClosedPort">Ports of this computer that stay closed whatever the list says: every TernarySim.</param>
    public GatewayPolicy(Func<uint, bool> isOwnAddress, Func<int, bool> isClosedPort, TimeProvider time)
    {
        _isOwnAddress = isOwnAddress;
        _isClosedPort = isClosedPort;
        _time = time;
    }

    public GatewayRules Rules
    {
        get => _rules;
        set => _rules = value;
    }

    /// <summary>For tests: addresses that are remembered.</summary>
    public int Remembered
    {
        get
        {
            lock (_gate)
            {
                return _found.Count;
            }
        }
    }

    /// <summary>Checks what the user wants to set, and puts it into one form.</summary>
    /// <exception cref="ApiException">A sentence about the first entry that cannot be used.</exception>
    public static GatewayRules Clean(GatewayRules wanted, Func<uint, bool> isOwnAddress, Func<int, bool> isClosedPort)
    {
        if (wanted.Entries.Count > MaxEntries)
        {
            throw ApiException.Bad($"The list can have {MaxEntries} entries.");
        }
        List<GatewayEntry> entries = new List<GatewayEntry>();
        foreach (GatewayEntry? entry in wanted.Entries)
        {
            if (entry?.Host is null)
            {
                throw ApiException.Bad("An entry needs a host name or an address.");
            }
            entries.Add(new GatewayEntry(CleanHost(entry, isOwnAddress, isClosedPort), CleanPorts(entry)));
        }
        return wanted with { Entries = entries };
    }

    /// <summary>The same with what this policy knows about the computer it runs on.</summary>
    public GatewayRules Clean(GatewayRules wanted)
    {
        return Clean(wanted, _isOwnAddress, _isClosedPort);
    }

    /// <summary>Whether a name may be looked up at all.</summary>
    /// <returns>The reason to refuse, or null.</returns>
    public string? MayAsk(string text)
    {
        GatewayRules rules = _rules;
        if (!rules.On)
        {
            return Reasons.Off;
        }
        if (!HostName.TryClean(text, out string name))
        {
            return "It is not a complete host name.";
        }
        return rules.AnyPublic || rules.Entries.Any((GatewayEntry entry) => Fits(entry, name)) ? null : "The name is not in the list.";
    }

    /// <summary>
    /// Takes the addresses that were found for a name, throws away those that may not be reached under it, and remembers the others, so that a
    /// connection to one of them is known to be meant for this name.
    /// </summary>
    public IReadOnlyList<uint> Accept(string text, IEnumerable<uint> addresses)
    {
        if (MayAsk(text) is not null || !HostName.TryClean(text, out string name))
        {
            return [];
        }
        GatewayRules rules = _rules;
        List<uint> usable = addresses.Distinct().Where((uint address) => !AddressRanges.IsNoTarget(address) && (IsPublic(address) || HasOwnEntry(rules, address)))
            .Take(MaxAddresses).ToList();
        DateTimeOffset now = _time.GetUtcNow();
        lock (_gate)
        {
            foreach (uint address in usable)
            {
                _found[(address, name)] = now + Memory;
            }
            if (_found.Count > MostRemembered)
            {
                // The oldest half goes at once, so that this does not happen with every name.
                foreach ((uint, string) old in _found.OrderBy((KeyValuePair<(uint, string), DateTimeOffset> one) => one.Value).Take(_found.Count - (MostRemembered / 2))
                    .Select((KeyValuePair<(uint, string), DateTimeOffset> one) => one.Key).ToList())
                {
                    _found.Remove(old);
                }
            }
        }
        return usable;
    }

    /// <summary>Whether this address may be reached now. To be asked for every connection, with the address it will go to.</summary>
    /// <param name="port">Without meaning for a ping.</param>
    /// <param name="name">The name the address was found with just now. Without it the names count that led to this address before.</param>
    public Verdict Check(GatewayProtocol protocol, uint address, int port, string? name = null)
    {
        GatewayRules rules = _rules;
        bool hasPort = protocol != GatewayProtocol.Ping;
        if (!rules.On)
        {
            return Refuse(Reasons.Off);
        }
        if (AddressRanges.IsNoTarget(address))
        {
            return Refuse("This address belongs to no computer outside.");
        }
        if (hasPort && port is < 1 or > MaxPort)
        {
            return Refuse("There is no such port.");
        }
        bool isOwn = IsThisComputer(address);
        if (hasPort && IsClosed(address, port))
        {
            return Refuse("This port belongs to TernarySim. It stays closed to programs in the machine.");
        }
        GatewayEntry[] own = rules.Entries.Where((GatewayEntry entry) => IsFor(entry, address)).ToArray();
        if (own.Any((GatewayEntry entry) => !hasPort || Opens(entry, port)))
        {
            return Allow(NameOf(address, name));
        }
        if (!IsPublic(address))
        {
            string kind = isOwn ? "this computer itself" : AddressRanges.KindOf(address) ?? "not public";
            return Refuse(own.Length > 0 ? WrongPort() : $"It is {kind} and needs an entry of its own.");
        }
        List<string> names = name is null ? NamesOf(address) : HostName.TryClean(name, out string clean) ? [clean] : [];
        bool isListed = own.Length > 0;
        foreach (string found in names)
        {
            foreach (GatewayEntry entry in rules.Entries.Where((GatewayEntry entry) => Fits(entry, found)))
            {
                if (!hasPort || Opens(entry, port))
                {
                    return Allow(found);
                }
                isListed = true;
            }
        }
        if (hasPort && MailPorts.Contains(port) && (rules.AnyPublic || isListed))
        {
            return Refuse($"Port {port} is for sending mail and has to be named in an entry.");
        }
        if (rules.AnyPublic)
        {
            return Allow(names.FirstOrDefault());
        }
        return Refuse(isListed ? WrongPort() : "The address is not in the list.");

        Verdict Allow(string? found)
        {
            return new Verdict(new Permit(protocol, address, port, found), null);
        }

        Verdict Refuse(string reason)
        {
            return new Verdict(null, reason);
        }

        string WrongPort()
        {
            return $"The list does not open port {port} there.";
        }
    }

    /// <summary>For the log: the name that led to this address last, or null.</summary>
    public string? NameOf(uint address, string? name = null)
    {
        return name ?? NamesOf(address).FirstOrDefault();
    }

    private static string CleanHost(GatewayEntry entry, Func<uint, bool> isOwnAddress, Func<int, bool> isClosedPort)
    {
        string host = entry.Host.Trim(' ');
        if (Ip4.TryParse(host, out uint address))
        {
            if (AddressRanges.IsNoTarget(address))
            {
                throw ApiException.Bad($"{host} belongs to no computer outside the simulated network.");
            }
            if (AddressRanges.IsLoopback(address) || isOwnAddress(address))
            {
                if (entry.Ports is null)
                {
                    throw ApiException.Bad($"{host} is this computer. Name the ports: many programs trust everybody who calls from the same computer.");
                }
                if (entry.Ports.FirstOrDefault(isClosedPort) is int closed and not 0)
                {
                    throw ApiException.Bad($"Port {closed} of {host} belongs to TernarySim. It stays closed to programs in the machine.");
                }
            }
            return host;
        }
        bool isFamily = host.StartsWith("*.", StringComparison.Ordinal);
        if (!HostName.TryClean(isFamily ? host[2..] : host, out string name))
        {
            throw ApiException.Bad(
                $"'{entry.Host}' cannot be an entry. Write a host name such as example.org, *.example.org for all names below it, or one address such as 93.184.216.34.");
        }
        return isFamily ? "*." + name : name;
    }

    private static int[]? CleanPorts(GatewayEntry entry)
    {
        if (entry.Ports is null)
        {
            return null;
        }
        if (entry.Ports.Count is 0 or > MaxPorts)
        {
            throw ApiException.Bad($"Name 1 to {MaxPorts} ports for {entry.Host}, or choose all ports.");
        }
        foreach (int port in entry.Ports)
        {
            if (port is < 1 or > MaxPort)
            {
                throw ApiException.Bad($"{port} is not a port. Ports go from 1 to {MaxPort}.");
            }
        }
        return [.. entry.Ports.Distinct().Order()];
    }

    private static bool Fits(GatewayEntry entry, string name)
    {
        return entry.Host.StartsWith("*.", StringComparison.Ordinal) ? name.EndsWith(entry.Host[1..], StringComparison.Ordinal) : name == entry.Host;
    }

    private static bool IsFor(GatewayEntry entry, uint address)
    {
        return Ip4.TryParse(entry.Host, out uint listed) && listed == address;
    }

    private static bool Opens(GatewayEntry entry, int port)
    {
        return entry.Ports?.Contains(port) ?? !MailPorts.Contains(port);
    }

    private static bool HasOwnEntry(GatewayRules rules, uint address)
    {
        return rules.Entries.Any((GatewayEntry entry) => IsFor(entry, address));
    }

    /// <summary>Whether this is a port of this computer that leads to a TernarySim. That can change while something is open.</summary>
    public bool IsClosed(uint address, int port)
    {
        return IsThisComputer(address) && _isClosedPort(port);
    }

    private bool IsThisComputer(uint address)
    {
        return AddressRanges.IsLoopback(address) || _isOwnAddress(address);
    }

    private bool IsPublic(uint address)
    {
        return AddressRanges.KindOf(address) is null && !_isOwnAddress(address);
    }

    /// <summary>The names that led to an address within the last hour, the latest first.</summary>
    private List<string> NamesOf(uint address)
    {
        DateTimeOffset now = _time.GetUtcNow();
        lock (_gate)
        {
            return _found.Where((KeyValuePair<(uint Address, string Name), DateTimeOffset> one) => one.Key.Address == address && one.Value > now)
                .OrderByDescending((KeyValuePair<(uint Address, string Name), DateTimeOffset> one) => one.Value)
                .Select((KeyValuePair<(uint Address, string Name), DateTimeOffset> one) => one.Key.Name).ToList();
        }
    }
}
