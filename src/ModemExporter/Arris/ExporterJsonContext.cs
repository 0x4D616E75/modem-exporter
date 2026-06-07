using System.Text.Json.Serialization;

namespace ModemExporter.Arris;

[JsonSerializable(typeof(EncryptedRequest))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(Dictionary<string, bool>))]
internal sealed partial class ExporterJsonContext : JsonSerializerContext;
