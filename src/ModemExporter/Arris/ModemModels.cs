namespace ModemExporter.Arris;

public sealed record ModemSnapshot(
    UserbarState Userbar,
    IReadOnlyDictionary<string, string> WanValues,
    IReadOnlyDictionary<string, string> Hardware,
    IReadOnlyDictionary<string, string> Software,
    IReadOnlyList<ChannelReading> DownstreamQam,
    IReadOnlyList<ChannelReading> DownstreamOfdm,
    IReadOnlyList<ChannelReading> UpstreamQam,
    IReadOnlyList<ChannelReading> UpstreamOfdma,
    CodewordReading? Codewords)
{
    public static ModemSnapshot Empty { get; } = new(
        UserbarState.Empty,
        new Dictionary<string, string>(),
        new Dictionary<string, string>(),
        new Dictionary<string, string>(),
        [],
        [],
        [],
        [],
        null);
}

public sealed record UserbarState(
    int? BatteryLevel,
    bool? InternetConnected,
    bool? EthernetEnabled,
    int? EthernetConnectedDevices,
    bool? WifiEnabled,
    int? WifiConnectedDevices,
    string? FirewallLevel)
{
    public static UserbarState Empty { get; } = new(null, null, null, null, null, null, null);
}

public sealed record ChannelReading(
    int Index,
    double? FrequencyMHz,
    double? PowerDbmv,
    double? SnrDb,
    double? SymbolRateKsymPerSecond,
    string? Modulation,
    string? LockStatus);

public sealed record CodewordReading(double? Unerrored, double? Correctable, double? Uncorrectable);
