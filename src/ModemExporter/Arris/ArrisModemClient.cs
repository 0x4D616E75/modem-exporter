using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ModemExporter.Arris;

public sealed class ArrisModemClient
{
    private static readonly Regex SaltRegex = new("sjclEncryptObj\\.salt\\s*=\\s*=*\\s*\"(?<value>[0-9a-fA-F]+)\"", RegexOptions.Compiled);
    private static readonly Regex IvRegex = new("sjclEncryptObj\\.iv\\s*=\\s*=*\\s*\"(?<value>[0-9a-fA-F]+)\"", RegexOptions.Compiled);
    private readonly HttpClient _httpClient;
    private readonly ExporterOptions _options;
    private readonly ModemParser _parser = new();
    private readonly SemaphoreSlim _scrapeLock = new(1, 1);
    private bool _authenticated;

    public ArrisModemClient(HttpClient httpClient, ExporterOptions options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public async Task<ModemSnapshot> ScrapeAsync(CancellationToken cancellationToken)
    {
        await _scrapeLock.WaitAsync(cancellationToken);
        try
        {
            if (!_authenticated)
            {
                await LoginAsync(cancellationToken);
                _authenticated = true;
            }

            try
            {
                return await ReadSnapshotAsync(cancellationToken);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Redirect or System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                _authenticated = false;
                await LoginAsync(cancellationToken);
                _authenticated = true;
                try
                {
                    return await ReadSnapshotAsync(cancellationToken);
                }
                catch (HttpRequestException retryEx) when (retryEx.StatusCode is System.Net.HttpStatusCode.Redirect or System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
                {
                    _authenticated = false;
                    throw;
                }
            }
        }
        finally
        {
            _scrapeLock.Release();
        }
    }

    private async Task<ModemSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken)
    {
        var userbar = await GetStringAsync("actionHandler/ajax_userbar.php", cancellationToken);
        var wan = await GetStringAsync("wan.php", cancellationToken);
        var hardware = await GetStringAsync("hardware.php", cancellationToken);
        var software = await GetStringAsync("software.php", cancellationToken);

        var snapshot = _parser.ParseWan(wan);
        snapshot = snapshot with
        {
            Userbar = _parser.ParseUserbar(userbar),
            Hardware = _parser.ParseLabelValues(hardware),
            Software = _parser.ParseLabelValues(software)
        };

        return snapshot;
    }

    private async Task LoginAsync(CancellationToken cancellationToken)
    {
        var loginHtml = await GetStringAsync("login.php", cancellationToken);
        var salt = MatchValue(SaltRegex, loginHtml, "salt");
        var iv = MatchValue(IvRegex, loginHtml, "iv");
        var crypto = new ArrisCrypto(_options.Password, salt, iv);

        var loginPayload = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["username"] = _options.Username,
            ["password"] = _options.Password
        }, ExporterJsonContext.Default.DictionaryStringString);

        var loginResponse = await PutEncryptedAsync("actionHandler/ajaxSet_login.php", loginPayload, crypto, cancellationToken);
        if (JsonBoolean(loginResponse, "session_overtake"))
        {
            if (!_options.AllowSessionTakeover)
            {
                throw new InvalidOperationException("The modem reports an active Web UI session. Set allow-session-takeover=true to permit takeover.");
            }

            var takeoverPayload = JsonSerializer.Serialize(new Dictionary<string, bool>
            {
                ["session_takeover"] = true
            }, ExporterJsonContext.Default.DictionaryStringBoolean);

            _ = await PutEncryptedAsync("actionHandler/ajaxSet_SessionActive.php", takeoverPayload, crypto, cancellationToken);
        }
    }

    private async Task<JsonDocument> PutEncryptedAsync(string path, string jsonPayload, ArrisCrypto crypto, CancellationToken cancellationToken)
    {
        var request = new EncryptedRequest(crypto.EncryptJson(jsonPayload), _options.Username);
        var requestBody = JsonSerializer.Serialize(request, ExporterJsonContext.Default.EncryptedRequest);
        using var content = new StringContent(requestBody, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var response = await _httpClient.PutAsync(path, content, cancellationToken);
        EnsureSuccess(response, $"put_{path}");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var rawDocument = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (rawDocument.RootElement.TryGetProperty("EncryptedData", out var encryptedData))
        {
            return JsonDocument.Parse(crypto.DecryptJson(encryptedData.GetString() ?? string.Empty));
        }

        return JsonDocument.Parse(rawDocument.RootElement.GetRawText());
    }

    private async Task<string> GetStringAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(path, cancellationToken);
        EnsureSuccess(response, $"get_{path}");
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private static void EnsureSuccess(HttpResponseMessage response, string operation)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(operation, null, response.StatusCode);
        }
    }

    private static string MatchValue(Regex regex, string html, string name)
    {
        var match = regex.Match(html);
        return match.Success ? match.Groups["value"].Value : throw new InvalidOperationException($"Could not find Arris login {name}.");
    }

    private static bool JsonBoolean(JsonDocument document, string propertyName)
    {
        return document.RootElement.TryGetProperty(propertyName, out var element) && element.ValueKind == JsonValueKind.True;
    }
}

public sealed record EncryptedRequest(
    [property: JsonPropertyName("EncryptedData")] string EncryptedData,
    [property: JsonPropertyName("user")] string User);
