using Microsoft.CodeAnalysis;

namespace Idempotent.SourceGenerators;

internal static class DiagnosticDescriptors
{
    private const string Category = "Idempotent.NET";

    internal static readonly DiagnosticDescriptor IDM001 = new(
        "IDM001",
        "Idempotency on safe HTTP method",
        "[Idempotent] on '{0}' is a no-op because GET/HEAD/OPTIONS are safe HTTP methods",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor IDM002 = new(
        "IDM002",
        "Missing 400 response documentation",
        "[Idempotent] with RequireKey=true on '{0}' but no 400 response is documented",
        Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor IDM003 = new(
        "IDM003",
        "IIdempotentRequest missing IdempotencyKey property",
        "Type '{0}' implements IIdempotentRequest<T> but is missing an IdempotencyKey string property",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
