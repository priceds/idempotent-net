using Idempotent.Parsing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public void T23_LooseMode_UnquotedAndQuoted_SameKey()
    {
        // Arrange
        const string rawUnquoted = "abc123";
        const string rawQuoted = "\"abc123\"";

        // Act
        var unquotedOk = IdempotencyHeaderParser.TryParse(
            rawUnquoted, looseMode: true, IdempotencyHeaderParser.DefaultMaxLength,
            out var keyUnquoted, out _);

        var quotedOk = IdempotencyHeaderParser.TryParse(
            rawQuoted, looseMode: true, IdempotencyHeaderParser.DefaultMaxLength,
            out var keyQuoted, out _);

        // Assert — both forms parse to the same key value
        unquotedOk.ShouldBeTrue();
        quotedOk.ShouldBeTrue();
        keyUnquoted.ShouldBe(keyQuoted);
    }

    [Fact]
    public void T24_StrictMode_UnquotedForm_Returns400()
    {
        // Arrange
        const string unquoted = "abc123";

        // Act
        var ok = IdempotencyHeaderParser.TryParse(
            unquoted, looseMode: false, IdempotencyHeaderParser.DefaultMaxLength,
            out _, out var error);

        // Assert
        ok.ShouldBeFalse();
        error.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void T25_HeaderWithCRLFInjection_Returns400()
    {
        // Arrange
        const string injected = "abc\r\nX-Injected: evil";

        // Act
        var ok = IdempotencyHeaderParser.TryParse(
            injected, looseMode: true, IdempotencyHeaderParser.DefaultMaxLength,
            out _, out var error);

        // Assert
        ok.ShouldBeFalse();
        error.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void T26_HeaderExceeds255Chars_Returns400()
    {
        // Arrange
        var tooLong = new string('a', 256);

        // Act
        var ok = IdempotencyHeaderParser.TryParse(
            tooLong, looseMode: true, IdempotencyHeaderParser.DefaultMaxLength,
            out _, out var error);

        // Assert
        ok.ShouldBeFalse();
        error.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void T27_HeaderWithInvalidChars_Returns400()
    {
        // Arrange
        const string invalidChars = "abc!@#";

        // Act
        var ok = IdempotencyHeaderParser.TryParse(
            invalidChars, looseMode: true, IdempotencyHeaderParser.DefaultMaxLength,
            out _, out var error);

        // Assert
        ok.ShouldBeFalse();
        error.ShouldNotBeNullOrEmpty();
    }
}
