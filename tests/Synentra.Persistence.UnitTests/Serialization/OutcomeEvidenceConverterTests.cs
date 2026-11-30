using FluentAssertions;
using Synentra.Domain.Execution.Evidence;
using Synentra.Persistence.Serialization;
using System.Text.Json;

namespace Synentra.Persistence.UnitTests.Serialization;

public class OutcomeEvidenceConverterTests
{
    private static OutcomeEvidence Sample(string? contradictionReason = null) =>
        OutcomeEvidence.Restore(
            id: "oe-1",
            executionId: "ex-1",
            status: default, // any OutcomeStatus value
            source: "test-source",
            predicateVersion: "v1",
            safeSummary: "summary",
            evidenceDigest: "digest",
            contradictionReason: contradictionReason,
            observedAt: new DateTimeOffset(2025, 01, 01, 0, 0, 0, TimeSpan.Zero));

    // -----------------------------------------------------------------------
    // Write shape
    // -----------------------------------------------------------------------

    [Fact]
    public void Write_EmitsAllExpectedProperties()
    {
        var json = JsonSerializer.Serialize(Sample(), PayloadCodec.Json);

        json.Should().Contain("\"id\"")
            .And.Contain("\"executionId\"")
            .And.Contain("\"status\"")
            .And.Contain("\"source\"")
            .And.Contain("\"predicateVersion\"")
            .And.Contain("\"safeSummary\"")
            .And.Contain("\"evidenceDigest\"")
            .And.Contain("\"contradictionReason\"")
            .And.Contain("\"observedAt\"");
    }

    [Fact]
    public void Write_EmitsCamelCasePropertyNames()
    {
        var json = JsonSerializer.Serialize(Sample(), PayloadCodec.Json);

        json.Should().NotContain("\"ExecutionId\"");
        json.Should().NotContain("\"PredicateVersion\"");
    }

    [Fact]
    public void Write_NullContradictionReason_EmitsJsonNull()
    {
        var json = JsonSerializer.Serialize(Sample(contradictionReason: null), PayloadCodec.Json);

        json.Should().Contain("\"contradictionReason\":null");
    }

    [Fact]
    public void Write_NonEmptyContradictionReason_PreservedVerbatim()
    {
        var json = JsonSerializer.Serialize(Sample(contradictionReason: "because"), PayloadCodec.Json);

        json.Should().Contain("\"contradictionReason\":\"because\"");
    }

    // -----------------------------------------------------------------------
    // Read
    // -----------------------------------------------------------------------

    [Fact]
    public void Read_RestoresAllProperties()
    {
        var original = Sample();
        var restored = JsonSerializer.Deserialize<OutcomeEvidence>(
            JsonSerializer.Serialize(original, PayloadCodec.Json), PayloadCodec.Json)!;

        restored.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Read_NullStringProperties_AreAccepted()
    {
        var json = """
            {
                "id": "oe-1",
                "executionId": "ex-1",
                "status": 0,
                "source": null,
                "predicateVersion": null,
                "safeSummary": null,
                "evidenceDigest": null,
                "contradictionReason": null,
                "observedAt": "2025-01-01T00:00:00Z"
            }
            """;

        var evidence = JsonSerializer.Deserialize<OutcomeEvidence>(json, PayloadCodec.Json)!;

        evidence.Source.Should().BeNull();
        evidence.PredicateVersion.Should().BeNull();
        evidence.SafeSummary.Should().BeNull();
        evidence.EvidenceDigest.Should().BeNull();
        evidence.ContradictionReason.Should().BeNull();
    }

    [Fact]
    public void Read_RequiresIdProperty()
    {
        var json = """{"executionId":"e","status":0,"observedAt":"2025-01-01T00:00:00Z"}""";

        Action act = () => JsonSerializer.Deserialize<OutcomeEvidence>(json, PayloadCodec.Json);
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Read_RequiresObservedAtProperty()
    {
        var json = """{"id":"i","executionId":"e","status":0}""";

        Action act = () => JsonSerializer.Deserialize<OutcomeEvidence>(json, PayloadCodec.Json);
        act.Should().Throw<KeyNotFoundException>();
    }

    // -----------------------------------------------------------------------
    // Round trip
    // -----------------------------------------------------------------------

    [Fact]
    public void RoundTrip_WithContradictionReason_PreservesValue()
    {
        var original = Sample(contradictionReason: "contradiction-text");
        var restored = JsonSerializer.Deserialize<OutcomeEvidence>(
            JsonSerializer.Serialize(original, PayloadCodec.Json), PayloadCodec.Json)!;

        restored.ContradictionReason.Should().Be("contradiction-text");
        restored.Id.Should().Be(original.Id);
        restored.ExecutionId.Should().Be(original.ExecutionId);
        restored.ObservedAt.Should().Be(original.ObservedAt);
    }
}