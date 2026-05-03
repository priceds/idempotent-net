using Idempotent.SourceGenerators.Analyzers;
using Idempotent.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public void T41_IdempotentOnSafeMethod_IDM001Warning_AnalyzerExists()
    {
        // Arrange / Act
        var analyzer = new IdempotentOnSafeMethodAnalyzer();

        // Assert
        analyzer.SupportedDiagnostics.ShouldContain(d => d.Id == "IDM001");
        analyzer.SupportedDiagnostics
            .First(d => d.Id == "IDM001")
            .DefaultSeverity
            .ShouldBe(DiagnosticSeverity.Warning);
    }

    [Fact]
    public void T42_IIdempotentRequest_WithoutIdempotencyKeyProperty_IDM003Error_AnalyzerExists()
    {
        // Arrange / Act
        var analyzer = new IIdempotentRequestAnalyzer();

        // Assert
        analyzer.SupportedDiagnostics.ShouldContain(d => d.Id == "IDM003");
        analyzer.SupportedDiagnostics
            .First(d => d.Id == "IDM003")
            .DefaultSeverity
            .ShouldBe(DiagnosticSeverity.Error);
    }

    [Fact]
    public void T43_IdempotencyRegistryGenerator_IsIncrementalGenerator()
    {
        // Verify the generator type exists and implements IIncrementalGenerator
        var generatorType = typeof(IdempotencyRegistryGenerator);

        generatorType.GetInterfaces()
            .ShouldContain(typeof(IIncrementalGenerator));
    }
}
