namespace ModemExporter;

public sealed record ExporterOptions(
    Uri ModemBaseUrl,
    string Username,
    string Password,
    string ListenUrl,
    TimeSpan ScrapeTimeout,
    bool AllowSessionTakeover)
{
    public const string Usage = "Usage: ModemExporter --modem-url http://192.168.0.1 --username admin --password <password> [--listen-url http://0.0.0.0:9467] [--scrape-timeout-seconds 10] [--allow-session-takeover true]\n"
        + "Environment: MODEM_EXPORTER_MODEM_URL, MODEM_EXPORTER_USERNAME, MODEM_EXPORTER_PASSWORD, MODEM_EXPORTER_LISTEN_URL, MODEM_EXPORTER_SCRAPE_TIMEOUT_SECONDS, MODEM_EXPORTER_ALLOW_SESSION_TAKEOVER";

    public static OptionsResult From(string[] args)
    {
        var values = ParseArgs(args);

        var modemUrl = Get(values, "modem-url", "MODEM_EXPORTER_MODEM_URL") ?? "http://192.168.0.1";
        var username = Get(values, "username", "MODEM_EXPORTER_USERNAME") ?? "admin";
        var password = Get(values, "password", "MODEM_EXPORTER_PASSWORD");
        var listenUrl = Get(values, "listen-url", "MODEM_EXPORTER_LISTEN_URL") ?? "http://0.0.0.0:9467";
        var scrapeTimeoutRaw = Get(values, "scrape-timeout-seconds", "MODEM_EXPORTER_SCRAPE_TIMEOUT_SECONDS") ?? "10";
        var allowTakeoverRaw = Get(values, "allow-session-takeover", "MODEM_EXPORTER_ALLOW_SESSION_TAKEOVER") ?? "false";

        if (!Uri.TryCreate(modemUrl, UriKind.Absolute, out var baseUri))
        {
            return OptionsResult.Invalid("Invalid modem URL.");
        }

        if (string.IsNullOrWhiteSpace(username))
        {
            return OptionsResult.Invalid("Username is required.");
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            return OptionsResult.Invalid("Password is required. Pass --password or MODEM_EXPORTER_PASSWORD.");
        }

        if (!int.TryParse(scrapeTimeoutRaw, out var scrapeTimeoutSeconds) || scrapeTimeoutSeconds < 1)
        {
            return OptionsResult.Invalid("Scrape timeout must be a positive integer number of seconds.");
        }

        if (!bool.TryParse(allowTakeoverRaw, out var allowSessionTakeover))
        {
            return OptionsResult.Invalid("Allow-session-takeover must be true or false.");
        }

        return OptionsResult.Valid(new ExporterOptions(
            EnsureTrailingSlash(baseUri),
            username.Trim().ToLowerInvariant(),
            password,
            listenUrl,
            TimeSpan.FromSeconds(scrapeTimeoutSeconds),
            allowSessionTakeover));
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < args.Length; i++)
        {
            var current = args[i];
            if (!current.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var keyValue = current[2..].Split('=', 2);
            if (keyValue.Length == 2)
            {
                values[keyValue[0]] = keyValue[1];
            }
            else if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                values[keyValue[0]] = args[++i];
            }
            else
            {
                values[keyValue[0]] = "true";
            }
        }

        return values;
    }

    private static string? Get(IReadOnlyDictionary<string, string> values, string key, string environmentVariable)
    {
        return values.TryGetValue(key, out var value) ? value : Environment.GetEnvironmentVariable(environmentVariable);
    }

    private static Uri EnsureTrailingSlash(Uri uri)
    {
        return uri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal) ? uri : new Uri(uri.AbsoluteUri + "/");
    }
}

public readonly struct OptionsResult
{
    private readonly ExporterOptions? _options;
    private readonly string? _error;

    private OptionsResult(ExporterOptions? options, string? error)
    {
        _options = options;
        _error = error;
    }

    public static OptionsResult Valid(ExporterOptions options) => new(options, null);

    public static OptionsResult Invalid(string error) => new(null, error);

    public bool TryGetOptions(out ExporterOptions options, out string error)
    {
        if (_options is not null)
        {
            options = _options;
            error = string.Empty;
            return true;
        }

        options = null!;
        error = _error ?? "Invalid options.";
        return false;
    }
}
