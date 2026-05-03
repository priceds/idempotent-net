using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Idempotent.SourceGenerators.Analyzers;

/// <summary>
/// Emits IDM002 (informational) when <c>[Idempotent(RequireKey = true)]</c> is present
/// but no 400 response type is documented via OpenAPI attributes.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IdempotentRequireKeyAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [DiagnosticDescriptors.IDM002];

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

        // Find [Idempotent] attribute with RequireKey = true
        AttributeData? idempotentAttr = null;
        foreach (AttributeData attr in method.GetAttributes())
        {
            if (attr.AttributeClass?.Name == "IdempotentAttribute")
            {
                idempotentAttr = attr;
                break;
            }
        }

        if (idempotentAttr == null)
            return;

        // Check if RequireKey = true
        bool requireKey = false;
        foreach (KeyValuePair<string, TypedConstant> namedArg in idempotentAttr.NamedArguments)
        {
            if (namedArg.Key == "RequireKey" && namedArg.Value.Value is true)
            {
                requireKey = true;
                break;
            }
        }

        if (!requireKey)
            return;

        // Check if there is a ProducesResponseType(400) or similar attribute documenting 400
        bool has400Response = false;
        foreach (AttributeData attr in method.GetAttributes())
        {
            string? attrName = attr.AttributeClass?.Name;
            if (attrName is "ProducesResponseTypeAttribute" or "SwaggerResponseAttribute")
            {
                foreach (TypedConstant arg in attr.ConstructorArguments)
                {
                    if (arg.Value is int statusCode && statusCode == 400)
                    {
                        has400Response = true;
                        break;
                    }
                }

                if (has400Response)
                    break;
            }
        }

        if (!has400Response)
        {
            Location? location = method.Locations.FirstOrDefault();
            if (location != null)
            {
                ctx.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.IDM002,
                    location,
                    method.Name));
            }
        }
    }
}
