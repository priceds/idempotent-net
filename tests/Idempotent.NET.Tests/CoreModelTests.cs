using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace Idempotent.Tests;

public sealed class CoreModelTests
{
    private static readonly Regex LowerHex64 = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

    [Fact]
    public void ComputeStorageKey_IsDeterministic_LowerHex64()
    {
        var key = new IdempotencyKey("client-key", "tenant-1", "POST", "/orders");

        var first = key.ComputeStorageKey();
        var second = key.ComputeStorageKey();

        first.ShouldBe(second);
        LowerHex64.IsMatch(first).ShouldBeTrue();
    }

    [Fact]
    public void ComputeStorageKey_Changes_WhenAnyComponentChanges()
    {
        var baseline = new IdempotencyKey("key", "scope", "POST", "/orders").ComputeStorageKey();

        var variants = new[]
        {
            new IdempotencyKey("key-2", "scope", "POST", "/orders"),
            new IdempotencyKey("key", "scope-2", "POST", "/orders"),
            new IdempotencyKey("key", "scope", "PATCH", "/orders"),
            new IdempotencyKey("key", "scope", "POST", "/payments"),
        };

        variants.Select(v => v.ComputeStorageKey()).ShouldAllBe(hash => hash != baseline);
    }

    [Fact]
    public void ComputeStorageKey_UsesSeparators_ToAvoidNaiveConcatenationCollisions()
    {
        var first = new IdempotencyKey("ab", "c", "POST", "/x");
        var second = new IdempotencyKey("a", "bc", "POST", "/x");

        first.ComputeStorageKey().ShouldNotBe(second.ComputeStorageKey());
    }

    [Fact]
    public void RequestFingerprint_UsesValueEquality_NotArrayReferenceEquality()
    {
        var leftBytes = SHA256.HashData("same-body"u8.ToArray());
        var rightBytes = SHA256.HashData("same-body"u8.ToArray());

        var left = new RequestFingerprint(leftBytes);
        var right = new RequestFingerprint(rightBytes);

        ReferenceEquals(leftBytes, rightBytes).ShouldBeFalse();
        left.Equals(right).ShouldBeTrue();
        (left == right).ShouldBeTrue();
    }

    [Fact]
    public void RequestFingerprint_DifferentBytes_AreNotEqual()
    {
        var left = new RequestFingerprint(SHA256.HashData("body-a"u8.ToArray()));
        var right = new RequestFingerprint(SHA256.HashData("body-b"u8.ToArray()));

        left.Equals(right).ShouldBeFalse();
        (left == right).ShouldBeFalse();
    }

    [Fact]
    public void RequestFingerprint_ToHexString_IsLowerHex64()
    {
        var fingerprint = new RequestFingerprint(SHA256.HashData("payload"u8.ToArray()));

        LowerHex64.IsMatch(fingerprint.ToHexString()).ShouldBeTrue();
    }
}
