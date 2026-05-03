using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Idempotent.SourceGenerators.Analyzers;

/// <summary>
/// Emits IDM001 when <c>[Idempotent]</c> is placed on a method decorated with a safe
/// HTTP method attribute (GET, HEAD, or OPTIONS).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IdempotentOnSafeMethodAnalyzer : DiagnosticAnalyzer
{
    private static readonly string[] SafeHttpAttributes =
        ["HttpGetAttribute", "HttpHeadAttribute", "HttpOptionsAttribute"];

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [DiagnosticDescriptors.IDM001];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeMethod, SymbolKind.Method);
    }

    private static void AnalyzeMethod(SymbolAnalysisContext ctx)
    {
        var method = (IMethodSymbol)ctx.Symbol;

        bool hasIdempotent = false;
        bool hasSafeHttpMethod = false;

        foreach (AttributeData attr in method.GetAttributes())
        {
            string? attrName = attr.AttributeClass?.Name;
            if (attrName == "IdempotentAttribute")
            {
                hasIdempotent = true;
            }
            else if (attrName != null && SafeHttpAttributes.Contains(attrName))
            {
                hasSafeHttpMethod = true;
            }
        }

        if (hasIdempotent && hasSafeHttpMethod)
        {
            Location? location = method.Locations.FirstOrDefault();
            if (location != null)
            {
                ctx.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.IDM001,
                    location,
                    method.Name));
            }
        }
    }
}
