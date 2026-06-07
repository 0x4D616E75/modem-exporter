using System.Net;
using ModemExporter;
using ModemExporter.Arris;

var optionsResult = ExporterOptions.From(args);
if (!optionsResult.TryGetOptions(out var options, out var error))
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine(ExporterOptions.Usage);
    return;
}

var builder = WebApplication.CreateSlimBuilder(args);
builder.WebHost.UseUrls(options.ListenUrl);

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(_ =>
{
    var handler = new HttpClientHandler
    {
        CookieContainer = new CookieContainer(),
        UseCookies = true,
        AllowAutoRedirect = false
    };

    return new HttpClient(handler)
    {
        BaseAddress = options.ModemBaseUrl,
        Timeout = options.ScrapeTimeout
    };
});
builder.Services.AddSingleton<ArrisModemClient>();
builder.Services.AddSingleton<PrometheusFormatter>();

var app = builder.Build();

app.MapGet("/", () => Results.Text("modem-exporter: scrape metrics at /metrics\n", "text/plain"));
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/metrics", async (ArrisModemClient client, PrometheusFormatter formatter, CancellationToken cancellationToken) =>
{
    var started = TimeProvider.System.GetTimestamp();

    try
    {
        var snapshot = await client.ScrapeAsync(cancellationToken);
        var elapsed = TimeProvider.System.GetElapsedTime(started);
        return Results.Text(formatter.FormatSuccess(snapshot, elapsed), PrometheusFormatter.ContentType);
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException or System.Security.Cryptography.CryptographicException)
    {
        var elapsed = TimeProvider.System.GetElapsedTime(started);
        return Results.Text(formatter.FormatFailure(elapsed, FailureReason(ex)), PrometheusFormatter.ContentType);
    }
});

app.Run();

static string FailureReason(Exception exception)
{
    return exception is HttpRequestException { StatusCode: { } statusCode }
        ? $"http_{(int)statusCode}_{SanitizeReason(exception.Message)}"
        : exception.GetType().Name;
}

static string SanitizeReason(string value)
{
    var builder = new System.Text.StringBuilder(value.Length);
    foreach (var character in value)
    {
        builder.Append(char.IsAsciiLetterOrDigit(character) ? char.ToLowerInvariant(character) : '_');
    }

    return builder.ToString().Trim('_');
}
