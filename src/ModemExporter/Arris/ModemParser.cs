using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModemExporter.Arris;

public sealed class ModemParser
{
    private static readonly Regex LabelValueRegex = new("<span[^>]*class=\"[^\"]*readonlyLabel[^\"]*\"[^>]*>(?<label>.*?)</span>\\s*<span[^>]*class=\"[^\"]*value[^\"]*\"[^>]*>(?<value>.*?)</span>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex HeadingRegex = new("<h[1-3][^>]*>(?<heading>.*?)</h[1-3]>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex TableRegex = new("<table[^>]*>(?<table>.*?)</table>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex RowRegex = new("<tr[^>]*>(?<row>.*?)</tr>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex CellRegex = new("<t[dh][^>]*>(?<cell>.*?)</t[dh]>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex NumberRegex = new("-?\\d+(?:\\.\\d+)?", RegexOptions.Compiled);
    private static readonly Regex ChannelDataRegex = new("channelData\\s*=\\s*(?<json>\\{.*?\\});", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    public ModemSnapshot ParseWan(string html)
    {
        var channelData = TryParseChannelData(html);

        return ModemSnapshot.Empty with
        {
            WanValues = ParseLabelValues(html),
            DownstreamQam = channelData is not null ? ParseJsonChannels(channelData.RootElement, "ds_channels") : ParseChannels(html, "Downstream QAM"),
            DownstreamOfdm = channelData is not null ? ParseJsonChannels(channelData.RootElement, "ofdm_channels") : ParseChannels(html, "Downstream OFDM"),
            UpstreamQam = channelData is not null ? ParseJsonChannels(channelData.RootElement, "us_channels") : ParseChannels(html, "Upstream QAM"),
            UpstreamOfdma = channelData is not null ? ParseJsonChannels(channelData.RootElement, "ofdma_channels") : ParseChannels(html, "Upstream OFDMA"),
            Codewords = channelData is not null ? ParseJsonCodewords(channelData.RootElement) : ParseCodewords(html)
        };
    }

    public IReadOnlyDictionary<string, string> ParseLabelValues(string html)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in LabelValueRegex.Matches(html))
        {
            var label = NormalizeLabel(Clean(match.Groups["label"].Value));
            var value = Clean(match.Groups["value"].Value);
            if (label.Length > 0 && value.Length > 0)
            {
                values[label] = value;
            }
        }

        return values;
    }

    public UserbarState ParseUserbar(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        return new UserbarState(
            IntProperty(root, "battery", "level"),
            BoolProperty(root, "internet", "connected"),
            BoolProperty(root, "ethernet", "enabled"),
            IntProperty(root, "ethernet", "connected_devices"),
            BoolProperty(root, "wifi", "enabled"),
            IntProperty(root, "wifi", "connected_devices"),
            StringProperty(root, "firewall", "level"));
    }

    private static IReadOnlyList<ChannelReading> ParseChannels(string html, string sectionName)
    {
        return ParseTableAfterHeading(html, sectionName)
            .Select(row => new ChannelReading(
                Index: (int)(Number(row, "Index") ?? 0),
                FrequencyMHz: Number(row, "Frequency (MHz)") ?? Number(row, "First Active Subcarrier (MHz)"),
                PowerDbmv: Number(row, "Power Level (dBmV)"),
                SnrDb: Number(row, "SNR (dB)") ?? Number(row, "Avg RxMER Data (dB)"),
                SymbolRateKsymPerSecond: Number(row, "Symbol Rate (KSym/sec)"),
                Modulation: Text(row, "Modulation"),
                LockStatus: Text(row, "Lock Status")))
            .Where(channel => channel.Index > 0)
            .ToArray();
    }

    private static CodewordReading? ParseCodewords(string html)
    {
        var rows = ParseTableAfterHeading(html, "CM Error Codewords");
        var row = rows.FirstOrDefault();
        return row is null
            ? null
            : new CodewordReading(Number(row, "Unerrored Codewords"), Number(row, "Correctable Codewords"), Number(row, "Uncorrectable Codewords"));
    }

    private static JsonDocument? TryParseChannelData(string html)
    {
        var match = ChannelDataRegex.Match(html);
        return match.Success ? JsonDocument.Parse(match.Groups["json"].Value) : null;
    }

    private static IReadOnlyList<ChannelReading> ParseJsonChannels(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return array.EnumerateArray()
            .Select(item => new ChannelReading(
                Index: (int)(JsonNumber(item, "ChannelID") ?? JsonNumber(item, "Index") ?? 0),
                FrequencyMHz: NormalizeFrequencyMHz(JsonNumber(item, "Frequency") ?? JsonNumber(item, "FirstActiveSubcarrier")),
                PowerDbmv: JsonNumber(item, "PowerLevel") ?? JsonNumber(item, "Power"),
                SnrDb: JsonNumber(item, "SNRLevel") ?? JsonNumber(item, "DataScAvgMer") ?? JsonNumber(item, "PlcScAvgMer"),
                SymbolRateKsymPerSecond: JsonNumber(item, "SymbolRate"),
                Modulation: JsonString(item, "Modulation"),
                LockStatus: JsonString(item, "LockStatus")))
            .Where(channel => channel.Index > 0)
            .ToArray();
    }

    private static CodewordReading? ParseJsonCodewords(JsonElement root)
    {
        if (!root.TryGetProperty("error_codewords", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var unerrored = 0d;
        var correctable = 0d;
        var uncorrectable = 0d;
        var found = false;

        foreach (var item in array.EnumerateArray())
        {
            found = true;
            unerrored += JsonNumber(item, "UnerroredCodewords") ?? 0;
            correctable += JsonNumber(item, "CorrectableCodewords") ?? 0;
            uncorrectable += JsonNumber(item, "UncorrectableCodewords") ?? 0;
        }

        return found ? new CodewordReading(unerrored, correctable, uncorrectable) : null;
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, string>> ParseTableAfterHeading(string html, string heading)
    {
        var headingMatch = HeadingRegex.Matches(html)
            .Cast<Match>()
            .FirstOrDefault(match => string.Equals(Clean(match.Groups["heading"].Value), heading, StringComparison.OrdinalIgnoreCase));
        if (headingMatch is null)
        {
            return [];
        }

        var tableMatch = TableRegex.Match(html, headingMatch.Index);
        if (!tableMatch.Success)
        {
            return [];
        }

        var rows = RowRegex.Matches(tableMatch.Groups["table"].Value)
            .Cast<Match>()
            .Select(match => CellRegex.Matches(match.Groups["row"].Value).Cast<Match>().Select(cell => Clean(cell.Groups["cell"].Value)).ToArray())
            .Where(cells => cells.Length > 0)
            .ToArray();

        if (rows.Length < 2)
        {
            return [];
        }

        var headers = rows[0];
        return rows.Skip(1)
            .Select(row => headers.Zip(row).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.OrdinalIgnoreCase))
            .ToArray();
    }

    private static string? Text(IReadOnlyDictionary<string, string> row, string key)
    {
        return row.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
    }

    private static double? Number(IReadOnlyDictionary<string, string> row, string key)
    {
        return row.TryGetValue(key, out var value) ? Number(value) : null;
    }

    public static double? Number(string value)
    {
        var match = NumberRegex.Match(value.Replace(',', '.'));
        return match.Success && double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    public static double? UptimeSeconds(string value)
    {
        var days = Regex.Match(value, "(?<value>\\d+)\\s*day", RegexOptions.IgnoreCase);
        var hours = Regex.Match(value, "(?<value>\\d+)\\s*h", RegexOptions.IgnoreCase);
        var minutes = Regex.Match(value, "(?<value>\\d+)\\s*m", RegexOptions.IgnoreCase);
        var seconds = Regex.Match(value, "(?<value>\\d+)\\s*s", RegexOptions.IgnoreCase);

        var total = 0d;
        if (days.Success) total += int.Parse(days.Groups["value"].Value, CultureInfo.InvariantCulture) * 86400;
        if (hours.Success) total += int.Parse(hours.Groups["value"].Value, CultureInfo.InvariantCulture) * 3600;
        if (minutes.Success) total += int.Parse(minutes.Groups["value"].Value, CultureInfo.InvariantCulture) * 60;
        if (seconds.Success) total += int.Parse(seconds.Groups["value"].Value, CultureInfo.InvariantCulture);

        return total > 0 ? total : null;
    }

    private static int? IntProperty(JsonElement root, string section, string property)
    {
        if (!root.TryGetProperty(section, out var sectionElement) || !sectionElement.TryGetProperty(property, out var element))
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number))
        {
            return number;
        }

        return element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), out var parsed) ? parsed : null;
    }

    private static bool? BoolProperty(JsonElement root, string section, string property)
    {
        if (!root.TryGetProperty(section, out var sectionElement) || !sectionElement.TryGetProperty(property, out var element))
        {
            return null;
        }

        return element.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
    }

    private static string? StringProperty(JsonElement root, string section, string property)
    {
        return root.TryGetProperty(section, out var sectionElement) && sectionElement.TryGetProperty(property, out var element)
            ? element.GetString()
            : null;
    }

    private static double? JsonNumber(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return null;
        }

        return property.ValueKind switch
        {
            JsonValueKind.Number when property.TryGetDouble(out var number) => number,
            JsonValueKind.String => Number(property.GetString() ?? string.Empty),
            _ => null
        };
    }

    private static string? JsonString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var property) ? property.GetString() : null;
    }

    private static double? NormalizeFrequencyMHz(double? frequency)
    {
        return frequency is null ? null : frequency > 10000 ? frequency / 1_000_000 : frequency;
    }

    private static string NormalizeLabel(string label)
    {
        return label.Trim().TrimEnd(':');
    }

    private static string Clean(string html)
    {
        var withoutTags = Regex.Replace(html, "<[^>]+>", " ");
        var decoded = WebUtility.HtmlDecode(withoutTags);
        return Regex.Replace(decoded, "\\s+", " ").Trim();
    }
}
