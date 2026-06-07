using ModemExporter.Arris;

namespace ModemExporter.Tests;

public sealed class CryptoTests
{
    [Fact]
    public void EncryptJson_matches_arris_sjcl_reference_vector()
    {
        var crypto = new ArrisCrypto("synthetic-password", "0011223344556677", "8899aabbccddeeff");

        var encrypted = crypto.EncryptJson("{\"username\":\"admin\",\"password\":\"synthetic-password\"}");

        Assert.Equal("c09216e7ecde2d63d12d59e9ff6ea9b706e65f3f941a038220a69ecdd1c73d04b3f13f4b0aec377c145b36e80b2df88f105aeabfc78cb2363ab970dae631dbeaa0034706", encrypted);
    }
}
