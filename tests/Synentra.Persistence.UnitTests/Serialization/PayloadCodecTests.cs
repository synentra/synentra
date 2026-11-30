using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Synentra.Persistence.Serialization;
using System.Text.Json;

namespace Synentra.Persistence.UnitTests.Serialization;

public class PayloadCodecTests
{
    public class TestPayload
    {
        public int Value { get; set; }
        public string? Name { get; set; }
        public DateTimeOffset Timestamp { get; set; }
    }

    private static (PayloadCodec codec, IDataProtectionProvider provider) NewCodec()
    {
        var provider = new EphemeralDataProtectionProvider();
        return (new PayloadCodec(provider), provider);
    }

    // -----------------------------------------------------------------------
    // Json options contract
    // -----------------------------------------------------------------------

    [Fact]
    public void Json_UsesWebDefaults_CamelCaseNaming()
    {
        var json = JsonSerializer.Serialize(new { PascalProperty = 1 }, PayloadCodec.Json);
        json.Should().Contain("\"pascalProperty\"");
    }

    [Fact]
    public void Json_IsCaseInsensitive()
    {
        PayloadCodec.Json.PropertyNameCaseInsensitive.Should().BeTrue();
    }

    [Fact]
    public void Json_RegistersAllRequiredConverters()
    {
        var names = PayloadCodec.Json.Converters.Select(c => c.GetType().Name).ToList();
        names.Should().Contain("ReadOnlyStringSetConverter");
        names.Should().Contain("ResourceDescriptorConverter");
        names.Should().Contain("OutcomeEvidenceConverter");
    }

    // -----------------------------------------------------------------------
    // Encode / Decode (protected path)
    // -----------------------------------------------------------------------

    [Fact]
    public void EncodeDecode_RoundTripsString()
    {
        var (codec, _) = NewCodec();
        codec.Decode<string>(codec.Encode("hello")).Should().Be("hello");
    }

    [Fact]
    public void EncodeDecode_RoundTripsInt()
    {
        var (codec, _) = NewCodec();
        codec.Decode<int>(codec.Encode(42)).Should().Be(42);
    }

    [Fact]
    public void EncodeDecode_RoundTripsComplexObject()
    {
        var (codec, _) = NewCodec();
        var original = new TestPayload { Value = 7, Name = "n", Timestamp = DateTimeOffset.UtcNow };

        codec.Decode<TestPayload>(codec.Encode(original)).Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Encode_ProducesCiphertext_NotPlaintext()
    {
        var (codec, _) = NewCodec();
        var encoded = codec.Encode("plain-secret-value");

        encoded.Should().NotContain("plain-secret-value");
    }

    [Fact]
    public void Encode_IsNonDeterministic_DueToIv()
    {
        var (codec, _) = NewCodec();
        var a = codec.Encode(42);
        var b = codec.Encode(42);

        a.Should().NotBe(b);
        codec.Decode<int>(a).Should().Be(codec.Decode<int>(b));
    }

    [Fact]
    public void Decode_RejectsPlainNonProtectedText()
    {
        var (codec, _) = NewCodec();
        codec.Invoking(c => c.Decode<string>("not-a-protected-payload"))
            .Should().Throw<Exception>();
    }

    [Fact]
    public void Decode_RejectsEmptyString()
    {
        var (codec, _) = NewCodec();
        codec.Invoking(c => c.Decode<string>("")).Should().Throw<Exception>();
    }

    [Fact]
    public void TwoCodecs_FromSameProvider_Interoperate()
    {
        var (codec1, provider) = NewCodec();
        var codec2 = new PayloadCodec(provider);

        var encoded = codec1.Encode(new TestPayload { Value = 1, Timestamp = DateTimeOffset.UtcNow });
        codec2.Decode<TestPayload>(encoded).Value.Should().Be(1);
    }

    // -----------------------------------------------------------------------
    // FromJson (plain path)
    // -----------------------------------------------------------------------

    [Fact]
    public void FromJson_ParsesPrimitive()
    {
        var (codec, _) = NewCodec();
        codec.FromJson<int>("42").Should().Be(42);
    }

    [Fact]
    public void FromJson_ParsesComplexObject()
    {
        var (codec, _) = NewCodec();
        var json = """{"value":7,"name":"n","timestamp":"2025-01-01T00:00:00Z"}""";

        codec.FromJson<TestPayload>(json).Should().Match<TestPayload>(p =>
            p.Value == 7 && p.Name == "n" && p.Timestamp.Year == 2025);
    }

    [Fact]
    public void FromJson_NullJson_ThrowsInvalidData()
    {
        var (codec, _) = NewCodec();

        Action act = () => codec.FromJson<TestPayload>("null");
        act.Should().Throw<InvalidDataException>().WithMessage("Stored payload is null.");
    }

    [Fact]
    public void FromJson_EmptyString_ThrowsJsonException()
    {
        var (codec, _) = NewCodec();
        codec.Invoking(c => c.FromJson<TestPayload>("")).Should().Throw<JsonException>();
    }

    [Fact]
    public void FromJson_TruncatedJson_ThrowsJsonException()
    {
        var (codec, _) = NewCodec();
        codec.Invoking(c => c.FromJson<TestPayload>("{")).Should().Throw<JsonException>();
    }

    // -----------------------------------------------------------------------
    // Converter integration (exercised via Json surface)
    // -----------------------------------------------------------------------

    [Fact]
    public void Json_SerializesIReadOnlySet_SortedAscendingOrdinal()
    {
        IReadOnlySet<string> set = new HashSet<string> { "c", "a", "b" };
        JsonSerializer.Serialize(set, PayloadCodec.Json).Should().Be("""["a","b","c"]""");
    }

    [Fact]
    public void Json_DeserializesIReadOnlySet_IntoHashSet()
    {
        var set = JsonSerializer.Deserialize<IReadOnlySet<string>>("""["a","b"]""", PayloadCodec.Json);
        set.Should().BeEquivalentTo(new HashSet<string> { "a", "b" });
    }
}