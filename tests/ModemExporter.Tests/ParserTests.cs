using System.Runtime.CompilerServices;
using ModemExporter.Arris;

namespace ModemExporter.Tests;

public sealed class ParserTests
{
    private readonly ModemParser _parser = new();

    [Fact]
    public void ParseWan_extracts_docsis_channels_and_codewords()
    {
        var snapshot = _parser.ParseWan(ReadMock("wan.php.html"));

        Assert.Equal("12 days 03h:04m:05s", snapshot.WanValues["System Uptime"]);
        Assert.Equal(2, snapshot.DownstreamQam.Count);
        Assert.Equal(603.0, snapshot.DownstreamQam[0].FrequencyMHz);
        Assert.Equal(41.2, snapshot.DownstreamQam[0].SnrDb);
        Assert.Equal(2, snapshot.UpstreamQam.Count);
        Assert.Equal(5120, snapshot.UpstreamQam[0].SymbolRateKsymPerSecond);
        Assert.NotNull(snapshot.Codewords);
        Assert.Equal(42, snapshot.Codewords.Uncorrectable);
    }

    [Fact]
    public void ParseUserbar_extracts_status_values()
    {
        var state = _parser.ParseUserbar(ReadMock("actionHandler/ajax_userbar.php.json"));

        Assert.True(state.InternetConnected);
        Assert.True(state.EthernetEnabled);
        Assert.False(state.WifiEnabled);
        Assert.Equal(0, state.EthernetConnectedDevices);
        Assert.Equal("Low", state.FirewallLevel);
    }

    [Fact]
    public void Formatter_writes_prometheus_metrics_without_sensitive_addresses()
    {
        var snapshot = _parser.ParseWan(ReadMock("wan.php.html")) with
        {
            Userbar = _parser.ParseUserbar(ReadMock("actionHandler/ajax_userbar.php.json")),
            Hardware = _parser.ParseLabelValues(ReadMock("hardware.php.html")),
            Software = _parser.ParseLabelValues(ReadMock("software.php.html"))
        };

        var output = new PrometheusFormatter().FormatSuccess(snapshot, TimeSpan.FromMilliseconds(125));

        Assert.Contains("modem_exporter_scrape_success 1", output);
        Assert.Contains("modem_docsis_downstream_qam_power_dbmv{channel=\"1\"} -1.2", output);
        Assert.Contains("modem_docsis_codewords_total{state=\"uncorrectable\"} 42", output);
        Assert.DoesNotContain("203.0.113", output);
        Assert.DoesNotContain("00:11:22", output);
    }

    private static string ReadMock(string relativePath, [CallerFilePath] string sourceFile = "")
    {
        var projectRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFile)!, "..", ".."));
        return File.ReadAllText(Path.Combine(projectRoot, "mocks", "arris-tg3442s", relativePath));
    }
}
