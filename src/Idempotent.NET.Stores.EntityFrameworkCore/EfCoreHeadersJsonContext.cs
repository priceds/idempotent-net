using System.Text.Json.Serialization;

namespace Idempotent.Stores.EntityFrameworkCore;

/// <summary>
/// Source-generated JSON context used for serialising response headers in the EF Core store.
/// </summary>
[JsonSerializable(typeof(Dictionary<string, string[]>))]
internal sealed partial class EfCoreHeadersJsonContext : JsonSerializerContext
{
}
