using System.Text.Json.Serialization;

namespace Idempotent.Stores.Sql;

/// <summary>
/// Source-generated JSON serialization context used to serialise and deserialise
/// response headers stored in the SQL idempotency table.
/// </summary>
[JsonSerializable(typeof(Dictionary<string, string[]>))]
internal sealed partial class SqlHeadersJsonContext : JsonSerializerContext
{
}
