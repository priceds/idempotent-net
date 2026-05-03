using System.Buffers;
using System.Text.Json;

namespace Idempotent.Fingerprinting;

/// <summary>
/// Produces a canonical (deterministic) UTF-8 JSON serialization of a
/// <see cref="JsonElement"/>.  Object keys are sorted lexicographically, whitespace is
/// removed, and numbers are re-serialized in their normalized form.  This is a simplified
/// implementation of RFC 8785 / JSON Canonicalization Scheme (JCS).
/// </summary>
internal static class JsonCanonicalizer
{
    /// <summary>
    /// Canonicalizes the UTF-8 JSON in <paramref name="json"/> and returns the result as a
    /// new byte array.
    /// </summary>
    /// <param name="json">Raw JSON bytes as a <see cref="ReadOnlyMemory{T}"/>.</param>
    /// <param name="excludeFields">
    /// A list of top-level field names to omit from the output.
    /// </param>
    /// <returns>Canonical UTF-8 JSON bytes.</returns>
    internal static byte[] Canonicalize(ReadOnlyMemory<byte> json, IList<string> excludeFields)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var buffer = new ArrayBufferWriter<byte>();
        using var canonWriter = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false });
        WriteCanonical(canonWriter, root, excludeFields.Count > 0 ? new HashSet<string>(excludeFields, StringComparer.Ordinal) : null, isRoot: true);
        canonWriter.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Writes a canonical JSON representation of <paramref name="element"/> to
    /// <paramref name="writer"/>.
    /// </summary>
    /// <param name="writer">The output writer.</param>
    /// <param name="element">The JSON element to canonicalize.</param>
    internal static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        WriteCanonical(writer, element, excludeFields: null, isRoot: false);
    }

    private static void WriteCanonical(
        Utf8JsonWriter writer,
        JsonElement element,
        HashSet<string>? excludeFields,
        bool isRoot)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                WriteCanonicalObject(writer, element, isRoot ? excludeFields : null);
                break;

            case JsonValueKind.Array:
                WriteCanonicalArray(writer, element);
                break;

            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;

            case JsonValueKind.Number:
                WriteCanonicalNumber(writer, element);
                break;

            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;

            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;

            default:
                // Null and Undefined
                writer.WriteNullValue();
                break;
        }
    }

    private static void WriteCanonicalObject(
        Utf8JsonWriter writer,
        JsonElement element,
        HashSet<string>? excludeFields)
    {
        writer.WriteStartObject();

        // Sort properties lexicographically (code-unit order, as per JCS).
        var properties = new List<JsonProperty>(element.EnumerateObject());
        properties.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));

        foreach (var property in properties)
        {
            if (excludeFields is not null && excludeFields.Contains(property.Name))
            {
                continue;
            }

            writer.WritePropertyName(property.Name);
            WriteCanonical(writer, property.Value, excludeFields: null, isRoot: false);
        }

        writer.WriteEndObject();
    }

    private static void WriteCanonicalArray(Utf8JsonWriter writer, JsonElement element)
    {
        writer.WriteStartArray();
        foreach (var item in element.EnumerateArray())
        {
            WriteCanonical(writer, item, excludeFields: null, isRoot: false);
        }
        writer.WriteEndArray();
    }

    private static void WriteCanonicalNumber(Utf8JsonWriter writer, JsonElement element)
    {
        // Prefer integer encoding to avoid floating-point representation issues.
        if (element.TryGetInt64(out var longValue))
        {
            writer.WriteNumberValue(longValue);
            return;
        }

        if (element.TryGetUInt64(out var ulongValue))
        {
            writer.WriteNumberValue(ulongValue);
            return;
        }

        if (element.TryGetDouble(out var doubleValue))
        {
            writer.WriteNumberValue(doubleValue);
            return;
        }

        // Preserve the raw text for decimal/big-integer values.
        writer.WriteRawValue(element.GetRawText());
    }
}
