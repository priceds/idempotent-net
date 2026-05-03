using System.Diagnostics.CodeAnalysis;

namespace Idempotent.Integration.Tests.TestApp;

/// <summary>
/// Entry-point marker class for <see cref="TestWebAppFactory"/>.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
    Justification = "WebApplicationFactory requires an entry-point type; instantiation is done via reflection.")]
internal sealed class TestProgram
{
    private TestProgram() { }
}
