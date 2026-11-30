using FluentAssertions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Synentra.Persistence.Common.Tests;

public class KeysTests
{
    // ---------- Shape / format ----------

    [Fact]
    public void Of_Returns64CharacterUppercaseHexString()
    {
        var result = Keys.Of("anything");

        result.Should().HaveLength(64);
        result.Should().MatchRegex("^[0-9A-F]{64}$");
    }

    [Fact]
    public void Of_WithNoArguments_Returns64CharacterUppercaseHexString()
    {
        Keys.Of().Should().MatchRegex("^[0-9A-F]{64}$");
    }

    [Fact]
    public void Of_WithManyArguments_Returns64CharacterUppercaseHexString()
    {
        Keys.Of("a", 1, 2L, 3.4, 5m, true, null).Should().MatchRegex("^[0-9A-F]{64}$");
    }

    // ---------- Determinism ----------

    [Fact]
    public void Of_IsDeterministic_ForSameInputs()
    {
        var first = Keys.Of("alpha", 42, true);
        var second = Keys.Of("alpha", 42, true);

        second.Should().Be(first);
    }

    [Fact]
    public void Of_IsDeterministic_AcrossDifferentArrayInstances()
    {
        object?[] a = { "x", 1, null };
        object?[] b = { "x", 1, null };

        Keys.Of(a).Should().Be(Keys.Of(b));
    }

    // ---------- Collisions / differentiation ----------

    [Fact]
    public void Of_ProducesDifferentKeys_ForDifferentInputs()
    {
        Keys.Of("alpha").Should().NotBe(Keys.Of("beta"));
    }

    [Fact]
    public void Of_ProducesDifferentKeys_ForDifferentOrder()
    {
        Keys.Of("alpha", "beta").Should().NotBe(Keys.Of("beta", "alpha"));
    }

    [Fact]
    public void Of_ProducesDifferentKeys_WhenPartCountDiffers()
    {
        Keys.Of("ab").Should().NotBe(Keys.Of("a", "b"));
    }

    // ---------- Null / empty handling ----------

    [Fact]
    public void Of_WithNoArguments_EqualsSha256OfEmptyJsonArray()
    {
        var expected = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("[]")));

        Keys.Of().Should().Be(expected);
    }

    [Fact]
    public void Of_WithNullArray_EqualsSha256OfJsonNull()
    {
        var expected = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("null")));

        // Passing null as the params array itself
        Keys.Of(null!).Should().Be(expected);
    }

    [Fact]
    public void Of_WithSingleNullElement_EqualsSha256OfJsonArrayWithNull()
    {
        var expected = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("[null]")));

        Keys.Of((object?)null).Should().Be(expected);
    }

    [Fact]
    public void Of_NullArray_DiffersFrom_SingleNullElement()
    {
        Keys.Of(null!).Should().NotBe(Keys.Of((object?)null));
    }

    // ---------- JSON serialization contract ----------

    [Theory]
    [InlineData("hello")]
    [InlineData(42)]
    [InlineData(true)]
    [InlineData(3.14)]
    public void Of_MatchesManualSha256OfJsonSerializedArguments(object input)
    {
        var json = JsonSerializer.Serialize(new object?[] { input });
        var expected = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(json)));

        Keys.Of(input).Should().Be(expected);
    }

    [Fact]
    public void Of_DoesNotHashRawString_ButItsJsonQuotedForm()
    {
        // "abc" JSON-serialized as an element is `["abc"]`, NOT the raw bytes "abc".
        var rawHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("abc")));

        Keys.Of("abc").Should().NotBe(rawHash);
    }

    [Fact]
    public void Of_SupportsAnonymousObjects()
    {
        var obj = new { Name = "test", Value = 42 };

        Keys.Of(obj).Should().MatchRegex("^[0-9A-F]{64}$");
    }

    [Fact]
    public void Of_ProducesDifferentKeys_ForDifferentAnonymousObjectShapes()
    {
        Keys.Of(new { A = 1 }).Should().NotBe(Keys.Of(new { A = 2 }));
    }

    // ---------- Now ----------

    [Fact]
    public void Now_IsBetweenBeforeAndAfterUtcMilliseconds()
    {
        var before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var result = Keys.Now;
        var after = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        result.Should().BeGreaterThanOrEqualTo(before);
        result.Should().BeLessThanOrEqualTo(after);
    }

    [Fact]
    public void Now_IsReasonablyCloseToUtcNow()
    {
        var result = Keys.Now;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        Math.Abs(now - result).Should().BeLessThan(2_000);
    }

    [Fact]
    public void Now_IsNonDecreasingAcrossCalls()
    {
        var first = Keys.Now;
        Thread.Sleep(20);
        var second = Keys.Now;

        second.Should().BeGreaterThanOrEqualTo(first);
        (second - first).Should().BeGreaterThanOrEqualTo(5);
    }

    [Fact]
    public void Now_IsPlausibleUnixMillisecondsTimestamp()
    {
        // Sanity: after 2024-01-01, before 2100-01-01.
        Keys.Now.Should().BeGreaterThan(1_704_067_200_000L);
        Keys.Now.Should().BeLessThan(4_102_444_800_000L);
    }
}