using FluentAssertions;
using Synentra.Domain.Resources.ValueObjects;
using Synentra.Persistence.Serialization;
using System.Text.Json;

namespace Synentra.Persistence.UnitTests.Serialization;

public class ResourceDescriptorConverterTests
{
    private static ResourceDescriptor Sample() => new(
        type: "document",
        id: "doc-1",
        securityScope: "scope-a",
        authorityDomain: "domain-x",
        version: "v1",
        trustedAttributes: new Dictionary<string, string> { ["k1"] = "v1", ["k2"] = "v2" },
        observedAt: new DateTimeOffset(2025, 01, 01, 12, 0, 0, TimeSpan.Zero));

    // -----------------------------------------------------------------------
    // Write shape
    // -----------------------------------------------------------------------

    [Fact]
    public void Write_EmitsAllExpectedProperties()
    {
        var json = JsonSerializer.Serialize(Sample(), PayloadCodec.Json);

        json.Should().Contain("\"type\"")
            .And.Contain("\"id\"")
            .And.Contain("\"securityScope\"")
            .And.Contain("\"authorityDomain\"")
            .And.Contain("\"version\"")
            .And.Contain("\"trustedAttributes\"")
            .And.Contain("\"observedAt\"");
    }

    [Fact]
    public void Write_EmitsCamelCasePropertyNames()
    {
        var json = JsonSerializer.Serialize(Sample(), PayloadCodec.Json);

        json.Should().NotContain("\"Type\"");
        json.Should().NotContain("\"SecurityScope\"");
    }

    [Fact]
    public void Write_EmitsTrustedAttributesAsObject()
    {
        var json = JsonSerializer.Serialize(Sample(), PayloadCodec.Json);

        json.Should().Contain("\"k1\":\"v1\"").And.Contain("\"k2\":\"v2\"");
    }

    // -----------------------------------------------------------------------
    // Read
    // -----------------------------------------------------------------------

    [Fact]
    public void Read_RestoresAllProperties()
    {
        var original = Sample();
        var json = JsonSerializer.Serialize(original, PayloadCodec.Json);

        var restored = JsonSerializer.Deserialize<ResourceDescriptor>(json, PayloadCodec.Json)!;

        restored.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Read_RequiresTypeProperty()
    {
        var json = """{"id":"i","securityScope":"s","authorityDomain":"d","version":"v","trustedAttributes":{},"observedAt":"2025-01-01T00:00:00Z"}""";

        Action act = () => JsonSerializer.Deserialize<ResourceDescriptor>(json, PayloadCodec.Json);
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Read_RequiresIdProperty()
    {
        var json = """{"type":"t","securityScope":"s","authorityDomain":"d","version":"v","trustedAttributes":{},"observedAt":"2025-01-01T00:00:00Z"}""";

        Action act = () => JsonSerializer.Deserialize<ResourceDescriptor>(json, PayloadCodec.Json);
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Read_RequiresObservedAtProperty()
    {
        var json = """{"type":"t","id":"i","securityScope":"s","authorityDomain":"d","version":"v","trustedAttributes":{}}""";

        Action act = () => JsonSerializer.Deserialize<ResourceDescriptor>(json, PayloadCodec.Json);
        act.Should().Throw<KeyNotFoundException>();
    }

    // -----------------------------------------------------------------------
    // Round trip
    // -----------------------------------------------------------------------

    [Fact]
    public void RoundTrip_PreservesAllProperties()
    {
        var original = Sample();
        var restored = JsonSerializer.Deserialize<ResourceDescriptor>(
            JsonSerializer.Serialize(original, PayloadCodec.Json), PayloadCodec.Json)!;

        restored.Type.Should().Be(original.Type);
        restored.Id.Should().Be(original.Id);
        restored.SecurityScope.Should().Be(original.SecurityScope);
        restored.AuthorityDomain.Should().Be(original.AuthorityDomain);
        restored.Version.Should().Be(original.Version);
        restored.ObservedAt.Should().Be(original.ObservedAt);
        restored.TrustedAttributes.Should().BeEquivalentTo(original.TrustedAttributes);
    }
}