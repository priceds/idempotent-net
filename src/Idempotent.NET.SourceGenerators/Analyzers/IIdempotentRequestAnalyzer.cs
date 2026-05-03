using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Idempotent.SourceGenerators.Analyzers;

/// <summary>
/// Emits IDM003 when a type implements <c>IIdempotentRequest&lt;T&gt;</c> but does not
/// declare an <c>IdempotencyKey</c> property of type <see cref="string"/>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IIdempotentRequestAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [DiagnosticDescriptors.IDM003];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
    }

    private static void AnalyzeNamedType(SymbolAnalysisContext ctx)
    {
        var type = (INamedTypeSymbol)ctx.Symbol;

        // Check if type implements IIdempotentRequest<T>
        bool implementsInterface = false;
        foreach (INamedTypeSymbol iface in type.AllInterfaces)
        {
            if (iface.Name == "IIdempotentRequest" && iface.TypeArguments.Length == 1)
            {
                implementsInterface = true;
                break;
            }
        }

        if (!implementsInterface)
            return;

        // Check if it has an IdempotencyKey property of type string
        bool hasKey = false;
        foreach (ISymbol member in type.GetMembers("IdempotencyKey"))
        {
            if (member is IPropertySymbol prop && prop.Type.SpecialType == SpecialType.System_String)
            {
                hasKey = true;
                break;
            }
        }

        if (!hasKey)
        {
            Location? location = type.Locations.FirstOrDefault();
            if (location != null)
            {
                ctx.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.IDM003,
                    location,
                    type.Name));
            }
        }
    }
}
