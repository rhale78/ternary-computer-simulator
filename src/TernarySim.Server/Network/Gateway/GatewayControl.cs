using System.Text.Json;
using TernarySim.Server.Web;
using TernarySim.Storage;

namespace TernarySim.Server.Network.Gateway;

/// <summary>What the page of this computer sees of the gateway and changes at it. The settings are kept in the database.</summary>
/// <param name="isLocked">--no-internet: it stays off until the server ends. What was saved before stays saved for a run without the option.</param>
internal sealed class GatewayControl(InternetGateway gateway, GatewayPolicy policy, GatewayLog log, VirtualNetwork network, AppDatabase database, bool isLocked)
{
    /// <summary>Not reachable through /api/settings, whose keys cannot contain a slash.</summary>
    private const string SettingKey = "network/gateway";

    private static readonly GatewayBounds Bounds = new GatewayBounds(
        GatewayLimits.Connections, GatewayLimits.Flows, GatewayLimits.NewPerSecond, GatewayLimits.NewBurst, GatewayLimits.PingsPerSecond,
        GatewayLimits.BytesPerSecond, (int)GatewayLimits.Silence.TotalSeconds);

    private readonly Lock _gate = new Lock();

    public InternetGateway Gateway => gateway;

    /// <summary>Takes over what was set the last time. To be called when the server listens and the network has started.</summary>
    public void Start()
    {
        lock (_gate)
        {
            GatewayRules saved = Saved();
            gateway.Apply(isLocked ? saved with { On = false } : saved);
        }
    }

    /// <exception cref="ApiException">Something in it cannot be used. Then nothing has changed.</exception>
    public void Choose(GatewayRules wanted)
    {
        if (isLocked && wanted.On)
        {
            throw ApiException.Conflict("The gateway is locked off: TernarySim was started with -NoInternet. Whoever may use the internet has to start it without that.");
        }
        lock (_gate)
        {
            GatewayRules rules = policy.Clean(wanted);
            // First the effect: should the database fail, off is off all the same.
            gateway.Apply(rules);
            database.SetSetting(SettingKey, JsonSerializer.Serialize(rules, GatewayJson.Default.GatewayRules));
        }
    }

    public GatewayStatus Describe()
    {
        GatewayRules rules = policy.Rules;
        return new GatewayStatus(rules.On, rules.AnyPublic, rules.Entries, rules.On && !network.IsPlug, isLocked, gateway.Connections, gateway.Flows, Bounds);
    }

    public IReadOnlyList<GatewayLogEntry> ReadLog()
    {
        return log.Read();
    }

    /// <summary>What cannot be read or used means off. Entries that are in order stay in the list, so that the user does not lose them.</summary>
    private GatewayRules Saved()
    {
        GatewayRules? saved;
        try
        {
            saved = database.GetSetting(SettingKey) is string json ? JsonSerializer.Deserialize(json, GatewayJson.Default.GatewayRules) : null;
        }
        catch (JsonException)
        {
            return GatewayRules.Default;
        }
        if (saved is null)
        {
            return GatewayRules.Default;
        }
        List<GatewayEntry> good = saved.Entries.Where((GatewayEntry entry) => IsUsable(saved with { Entries = [entry] })).ToList();
        return good.Count == saved.Entries.Count && IsUsable(saved)
            ? policy.Clean(saved)
            : new GatewayRules(false, false, [.. good.SelectMany((GatewayEntry entry) => policy.Clean(saved with { Entries = [entry] }).Entries)]);
    }

    private bool IsUsable(GatewayRules rules)
    {
        try
        {
            policy.Clean(rules);
            return true;
        }
        catch (ApiException)
        {
            return false;
        }
    }
}
