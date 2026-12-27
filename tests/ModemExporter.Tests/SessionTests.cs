using System.Net;
using System.Runtime.CompilerServices;
using ModemExporter;
using ModemExporter.Arris;

namespace ModemExporter.Tests;

public sealed class SessionTests
{
    [Fact]
    public async Task Reuses_session_and_reauthenticates_after_expiry()
    {
        var handler = new ModemHandler();
        var client = CreateClient(handler);

        await client.ScrapeAsync(CancellationToken.None);
        await client.ScrapeAsync(CancellationToken.None);
        Assert.Equal(1, handler.Logins);

        handler.Expire = true;
        await client.ScrapeAsync(CancellationToken.None);
        Assert.Equal(2, handler.Logins);
        await client.ScrapeAsync(CancellationToken.None);
        Assert.Equal(2, handler.Logins);
    }

    [Fact]
    public async Task Concurrent_scrapes_share_one_login()
    {
        var handler = new ModemHandler();
        var client = CreateClient(handler);
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => client.ScrapeAsync(CancellationToken.None)));
        Assert.Equal(1, handler.Logins);
    }

    private static ArrisModemClient CreateClient(ModemHandler handler) => new(
        new HttpClient(handler) { BaseAddress = new Uri("http://modem/") },
        new ExporterOptions(new Uri("http://modem/"), "admin", "password", "http://localhost:9467", TimeSpan.FromSeconds(10), false));

    private sealed class ModemHandler : HttpMessageHandler
    {
        public int Logins { get; private set; }
        public bool Expire { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Yield();
            var path = request.RequestUri!.AbsolutePath.TrimStart('/');
            if (path == "login.php")
                return Reply("sjclEncryptObj.salt = \"0011223344556677\"; sjclEncryptObj.iv = \"8899aabbccddeeff\";");
            if (path == "actionHandler/ajaxSet_login.php")
            {
                Logins++;
                return Reply("{}");
            }
            if (Expire)
            {
                Expire = false;
                return new HttpResponseMessage(HttpStatusCode.Redirect);
            }
            var file = path == "actionHandler/ajax_userbar.php" ? path + ".json" : path + ".html";
            return Reply(File.ReadAllText(Path.Combine(MockRoot(), file)));
        }

        private static HttpResponseMessage Reply(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
        private static string MockRoot([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "mocks", "arris-tg3442s"));
    }
}
