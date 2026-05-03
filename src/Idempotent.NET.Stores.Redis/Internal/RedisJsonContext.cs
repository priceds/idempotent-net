using System.Text.Json.Serialization;
using Idempotent.Stores.Redis.Internal;

namespace Idempotent.Stores.Redis.Internal;

/// <summary>
/// Source-generated JSON context for AOT-compatible serialization of Redis store DTOs.
/// </summary>
[JsonSerializable(typeof(RedisEntrySerializer.EntryDto))]
[JsonSerializable(typeof(Dictionary<string, string[]>))]
internal sealed partial class RedisJsonContext : JsonSerializerContext
{
}
