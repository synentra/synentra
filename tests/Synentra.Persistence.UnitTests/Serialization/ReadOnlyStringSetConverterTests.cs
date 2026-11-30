using FluentAssertions;
using Synentra.Persistence.Serialization;
using System.Text.Json;

namespace Synentra.Persistence.UnitTests.Serialization;

public class ReadOnlyStringSetConverterTests
{
    // All tests go through PayloadCodec.Json, which is the public surface that
    // instantiates this converter. This avoids requiring InternalsVisibleTo.

    private static string Write(IReadOnlySet<string> value) =>
        JsonSerializer.Serialize(value, PayloadCodec.Json);

    private static IReadOnlySet<string>? Read(string json) =>
        JsonSerializer.Deserialize<IReadOnlySet<string>>(json, PayloadCodec.Json);

    // -----------------------------------------------------------------------
    // Write
    // -----------------------------------------------------------------------

    [Fact]
    public void Write_EmptySet_ProducesEmptyArray()
    {
        Write(new HashSet<string>()).Should().Be("[]");
    }

    [Fact]
    public void Write_SingleElement()
    {
        Write(new HashSet<string> { "x" }).Should().Be("""["x"]""");
    }

    [Fact]
    public void Write_SortsElementsAscending()
    {
        Write(new HashSet<string> { "c", "a", "b" }).Should().Be("""["a","b","c"]""");
    }

    [Fact]
    public void Write_UsesOrdinalComparison_NotCulture()
    {
        // Ordinal: 'A' (65) < 'Z' (90) < 'a' (97) — uppercase sorts before lowercase
        Write(new HashSet<string> { "a", "Z", "A" })
            .Should().Be("""["A","Z","a"]""");
    }

    [Fact]
    public void Write_IsDeterministic_RegardlessOfInsertionOrder()
    {
        var a = Write(new HashSet<string> { "z", "y", "x" });
        var b = Write(new HashSet<string> { "x", "z", "y" });

        a.Should().Be(b);
    }

    [Fact]
    public void Write_PreservesNonAsciiCharacters()
    {
        var json = Write(new HashSet<string> { "é", "a", "b" });

        JsonDocument.Parse(json)
            .RootElement
            .EnumerateArray()
            .Select(element => element.GetString())
            .Should()
            .Contain("é");
    }

    // -----------------------------------------------------------------------
    // Read
    // -----------------------------------------------------------------------

    [Fact]
    public void Read_EmptyArray_ReturnsEmptySet()
    {
        Read("[]").Should().BeEmpty();
    }

    [Fact]
    public void Read_PopulatesHashSetWithAllElements()
    {
        Read("""["a","b","c"]""").Should().BeEquivalentTo(new[] { "a", "b", "c" });
    }

    [Fact]
    public void Read_AcceptsDuplicateElements_CollapsesToSet()
    {
        Read("""["a","a","b"]""").Should().BeEquivalentTo(new[] { "a", "b" });
    }

    [Fact]
    public void Read_NullToken_ReturnsNull()
    {
        Read("null").Should().BeNull();
    }

    // -----------------------------------------------------------------------
    // Round trip
    // -----------------------------------------------------------------------

    [Fact]
    public void RoundTrip_PreservesSetContents()
    {
        IReadOnlySet<string> original = new HashSet<string> { "a", "b", "c" };

        Read(Write(original)).Should().BeEquivalentTo(original);
    }

    [Fact]
    public void RoundTrip_StableJsonAcrossEncodings()
    {
        IReadOnlySet<string> set = new HashSet<string> { "c", "a", "b" };

        Write(set).Should().Be(Write(Read(Write(set))));
    }
}