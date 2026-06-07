using System.Globalization;
using System.Text;

namespace ModemExporter.Arris;

public sealed class PrometheusFormatter
{
    public const string ContentType = "text/plain; version=0.0.4; charset=utf-8";

    public string FormatSuccess(ModemSnapshot snapshot, TimeSpan scrapeDuration)
    {
        var builder = new StringBuilder();
        WriteScrapeState(builder, success: true, scrapeDuration);
        WriteUserbar(builder, snapshot.Userbar);
        WriteInfo(builder, "modem_hardware_info", snapshot.Hardware, ["Model", "Vendor", "Hardware Revision"]);
        WriteInfo(builder, "modem_software_info", snapshot.Software, ["Software Image Name", "Firmware Version"]);
        WriteMemory(builder, snapshot.Hardware);
        WriteUptime(builder, snapshot.WanValues);
        WriteChannels(builder, "downstream_qam", snapshot.DownstreamQam, includeSnr: true, includeSymbolRate: false);
        WriteChannels(builder, "downstream_ofdm", snapshot.DownstreamOfdm, includeSnr: true, includeSymbolRate: false);
        WriteChannels(builder, "upstream_qam", snapshot.UpstreamQam, includeSnr: false, includeSymbolRate: true);
        WriteChannels(builder, "upstream_ofdma", snapshot.UpstreamOfdma, includeSnr: false, includeSymbolRate: true);
        WriteCodewords(builder, snapshot.Codewords);
        return builder.ToString();
    }

    public string FormatFailure(TimeSpan scrapeDuration, string reason = "unknown")
    {
        var builder = new StringBuilder();
        WriteScrapeState(builder, success: false, scrapeDuration);
        builder.AppendLine("# HELP modem_exporter_scrape_error_info Last scrape error category without secrets.");
        builder.AppendLine("# TYPE modem_exporter_scrape_error_info gauge");
        builder.Append("modem_exporter_scrape_error_info{reason=\"").Append(EscapeLabel(reason)).AppendLine("\"} 1");
        return builder.ToString();
    }

    private static void WriteScrapeState(StringBuilder builder, bool success, TimeSpan duration)
    {
        builder.AppendLine("# HELP modem_exporter_scrape_success Whether the last modem scrape succeeded.");
        builder.AppendLine("# TYPE modem_exporter_scrape_success gauge");
        builder.Append("modem_exporter_scrape_success ").AppendLine(success ? "1" : "0");
        builder.AppendLine("# HELP modem_exporter_scrape_duration_seconds Duration of the last modem scrape.");
        builder.AppendLine("# TYPE modem_exporter_scrape_duration_seconds gauge");
        WriteSample(builder, "modem_exporter_scrape_duration_seconds", duration.TotalSeconds);
    }

    private static void WriteUserbar(StringBuilder builder, UserbarState state)
    {
        WriteOptional(builder, "modem_internet_connected", "Whether the modem reports Internet connectivity.", state.InternetConnected);
        WriteOptional(builder, "modem_ethernet_enabled", "Whether Ethernet is enabled.", state.EthernetEnabled);
        WriteOptional(builder, "modem_wifi_enabled", "Whether Wi-Fi is enabled.", state.WifiEnabled);
        WriteOptional(builder, "modem_battery_level_percent", "Battery level percentage, if installed.", state.BatteryLevel is >= 0 ? state.BatteryLevel : null);
        WriteOptional(builder, "modem_ethernet_connected_devices", "Number of connected Ethernet devices.", state.EthernetConnectedDevices);
        WriteOptional(builder, "modem_wifi_connected_devices", "Number of connected Wi-Fi devices.", state.WifiConnectedDevices);

        if (!string.IsNullOrWhiteSpace(state.FirewallLevel))
        {
            builder.AppendLine("# HELP modem_firewall_info Firewall level reported by the modem.");
            builder.AppendLine("# TYPE modem_firewall_info gauge");
            builder.Append("modem_firewall_info{level=\"").Append(EscapeLabel(state.FirewallLevel)).AppendLine("\"} 1");
        }
    }

    private static void WriteInfo(StringBuilder builder, string metric, IReadOnlyDictionary<string, string> values, IReadOnlyList<string> labels)
    {
        var selected = labels.Where(values.ContainsKey).ToArray();
        if (selected.Length == 0)
        {
            return;
        }

        builder.Append("# HELP ").Append(metric).AppendLine(" Static modem metadata with sanitized low-cardinality labels.");
        builder.Append("# TYPE ").Append(metric).AppendLine(" gauge");
        builder.Append(metric).Append('{');
        builder.Append(string.Join(',', selected.Select(label => ToLabelName(label) + "=\"" + EscapeLabel(values[label]) + "\"")));
        builder.AppendLine("} 1");
    }

    private static void WriteMemory(StringBuilder builder, IReadOnlyDictionary<string, string> hardware)
    {
        var mappings = new[]
        {
            (Label: "DRAM Total Memory", Area: "dram", State: "total"),
            (Label: "DRAM Used Memory", Area: "dram", State: "used"),
            (Label: "DRAM Available Memory", Area: "dram", State: "available"),
            (Label: "Flash Total Memory", Area: "flash", State: "total"),
            (Label: "Flash Used Memory", Area: "flash", State: "used"),
            (Label: "Flash Available Memory", Area: "flash", State: "available")
        };

        var wroteHeader = false;
        foreach (var mapping in mappings)
        {
            if (!hardware.TryGetValue(mapping.Label, out var value) || ModemParser.Number(value) is not { } number)
            {
                continue;
            }

            if (!wroteHeader)
            {
                builder.AppendLine("# HELP modem_memory_bytes Modem memory values. The modem reports MB; exporter converts to bytes.");
                builder.AppendLine("# TYPE modem_memory_bytes gauge");
                wroteHeader = true;
            }

            builder.Append("modem_memory_bytes{area=\"").Append(mapping.Area).Append("\",state=\"").Append(mapping.State).Append("\"} ");
            builder.AppendLine(Format(number * 1024 * 1024));
        }
    }

    private static void WriteUptime(StringBuilder builder, IReadOnlyDictionary<string, string> wanValues)
    {
        if (wanValues.TryGetValue("System Uptime", out var uptime) && ModemParser.UptimeSeconds(uptime) is { } seconds)
        {
            builder.AppendLine("# HELP modem_system_uptime_seconds System uptime reported by the modem.");
            builder.AppendLine("# TYPE modem_system_uptime_seconds gauge");
            WriteSample(builder, "modem_system_uptime_seconds", seconds);
        }
    }

    private static void WriteChannels(StringBuilder builder, string group, IReadOnlyList<ChannelReading> channels, bool includeSnr, bool includeSymbolRate)
    {
        if (channels.Count == 0)
        {
            return;
        }

        WriteChannelMetric(builder, $"modem_docsis_{group}_frequency_hz", "DOCSIS channel frequency.", channels, c => c.FrequencyMHz * 1_000_000);
        WriteChannelMetric(builder, $"modem_docsis_{group}_power_dbmv", "DOCSIS channel power level.", channels, c => c.PowerDbmv);
        if (includeSnr)
        {
            WriteChannelMetric(builder, $"modem_docsis_{group}_snr_db", "DOCSIS downstream SNR/RxMER.", channels, c => c.SnrDb);
        }

        if (includeSymbolRate)
        {
            WriteChannelMetric(builder, $"modem_docsis_{group}_symbol_rate_ksym_per_second", "DOCSIS upstream symbol rate.", channels, c => c.SymbolRateKsymPerSecond);
        }

        builder.Append("# HELP modem_docsis_").Append(group).AppendLine("_lock_status DOCSIS channel lock status, 1 for locked.");
        builder.Append("# TYPE modem_docsis_").Append(group).AppendLine("_lock_status gauge");
        foreach (var channel in channels)
        {
            builder.Append("modem_docsis_").Append(group).Append("_lock_status{channel=\"").Append(channel.Index).Append("\",status=\"").Append(EscapeLabel(channel.LockStatus ?? "unknown")).Append("\"} ");
            builder.AppendLine(IsLocked(channel.LockStatus) ? "1" : "0");
        }
    }

    private static void WriteChannelMetric(StringBuilder builder, string name, string help, IReadOnlyList<ChannelReading> channels, Func<ChannelReading, double?> value)
    {
        builder.Append("# HELP ").Append(name).Append(' ').AppendLine(help);
        builder.Append("# TYPE ").Append(name).AppendLine(" gauge");

        foreach (var channel in channels)
        {
            if (value(channel) is not { } number)
            {
                continue;
            }

            builder.Append(name).Append("{channel=\"").Append(channel.Index).Append("\"} ").AppendLine(Format(number));
        }
    }

    private static void WriteCodewords(StringBuilder builder, CodewordReading? codewords)
    {
        if (codewords is null)
        {
            return;
        }

        builder.AppendLine("# HELP modem_docsis_codewords_total DOCSIS codeword counters.");
        builder.AppendLine("# TYPE modem_docsis_codewords_total counter");
        WriteLabeledSample(builder, "modem_docsis_codewords_total", "state", "unerrored", codewords.Unerrored);
        WriteLabeledSample(builder, "modem_docsis_codewords_total", "state", "correctable", codewords.Correctable);
        WriteLabeledSample(builder, "modem_docsis_codewords_total", "state", "uncorrectable", codewords.Uncorrectable);
    }

    private static void WriteOptional(StringBuilder builder, string name, string help, bool? value)
    {
        if (value.HasValue)
        {
            WriteOptional(builder, name, help, value.Value ? 1 : 0);
        }
    }

    private static void WriteOptional(StringBuilder builder, string name, string help, int? value)
    {
        if (value.HasValue)
        {
            builder.Append("# HELP ").Append(name).Append(' ').AppendLine(help);
            builder.Append("# TYPE ").Append(name).AppendLine(" gauge");
            WriteSample(builder, name, value.Value);
        }
    }

    private static void WriteSample(StringBuilder builder, string name, double value)
    {
        builder.Append(name).Append(' ').AppendLine(Format(value));
    }

    private static void WriteLabeledSample(StringBuilder builder, string name, string labelName, string labelValue, double? value)
    {
        if (value is null)
        {
            return;
        }

        builder.Append(name).Append('{').Append(labelName).Append("=\"").Append(EscapeLabel(labelValue)).Append("\"} ").AppendLine(Format(value.Value));
    }

    private static bool IsLocked(string? status)
    {
        return status?.Contains("lock", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static string ToLabelName(string value)
    {
        return value.ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
    }

    private static string EscapeLabel(string value)
    {
        return value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
    }

    private static string Format(double value)
    {
        return value.ToString("0.###############", CultureInfo.InvariantCulture);
    }
}
