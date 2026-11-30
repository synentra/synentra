using FluentAssertions;
using Synentra.Domain.Approvals;
using Synentra.Domain.Execution;
using Synentra.Domain.Invocations.ValueObjects;
using Synentra.Persistence.Serialization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Synentra.Persistence.UnitTests.Serialization;

public class AggregateReaderTests
{
    // -------------------------------------------------------------------
    // Value-object factories — the ONLY place to adjust if your domain
    // types don't expose `new InvocationId(string)` / `new BindingDigest(string)`.
    // -------------------------------------------------------------------
    private static InvocationId SampleInvocationId() => new(Guid.Parse("12345678-1234-1234-1234-123456789012"));
    private static BindingDigest SampleBindingDigest() => new("d2a4f8b9c1e7a6f03b5d8c9e2a4f6b1d7c8e9f0a1b2c3d4e5f60718293a4b5c6");

    private static JsonElement Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    private static JsonElement SerializeAndRemove<T>(T value, params string[] propertyNames)
    {
        var node = JsonSerializer.SerializeToNode(value, PayloadCodec.Json)!.AsObject();

        var actualKeys = node.Select(kv => kv.Key).ToList();
        foreach (var name in propertyNames)
        {
            if (!actualKeys.Contains(name, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Cannot remove '{name}' from serialized {typeof(T).Name} — " +
                    $"the property is not present as a top-level key. " +
                    $"Actual keys: [{string.Join(", ", actualKeys)}]");
            }
        }

        var excluded = new HashSet<string>(propertyNames, StringComparer.Ordinal);
        var filtered = new JsonObject();
        foreach (var kvp in node)
        {
            if (!excluded.Contains(kvp.Key))
                filtered[kvp.Key] = kvp.Value?.DeepClone();
        }

        var result = JsonSerializer.SerializeToElement(filtered, PayloadCodec.Json);

        // Belt-and-braces: prove the removal actually landed in the serialized form.
        foreach (var name in propertyNames)
        {
            if (result.TryGetProperty(name, out _))
            {
                throw new InvalidOperationException(
                    $"BUG: '{name}' is still present after rebuild for {typeof(T).Name}.");
            }
        }

        return result;
    }

    private static JsonElement Serialize<T>(T value) =>
        JsonSerializer.SerializeToElement(value, PayloadCodec.Json);

    // -------------------------------------------------------------------
    // Fixtures
    // -------------------------------------------------------------------
    private static Approval ValidApproval() => Approval.Restore(
        id: "id-1",
        invocationId: SampleInvocationId(),
        digest: SampleBindingDigest(),
        agentId: "agent-1",
        operationId: "op-1",
        bindingId: "bind-1",
        grantId: null,
        policyRevision: "rev-1",
        reviewRevision: "rev-1",
        scope: "scope-1",
        expiresAt: new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero),
        createdAt: new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
        status: default,
        reviewerId: null,
        resolvedAt: null);

    private static ExecutionRecord ValidExecution() => ExecutionRecord.Restore(
        id: "e-1",
        invocationId: SampleInvocationId(),
        status: default,
        upstream: null,
        dispatched: null,
        responded: null,
        error: null,
        responsePayload: null,
        responseStatusCode: null);

    // ===================================================================
    // Approval
    // ===================================================================

    [Fact]
    public void Approval_ValidSerializedAggregate_RoundTrips()
    {
        var approval = AggregateReader.Approval(Serialize(ValidApproval()));

        approval.Id.Should().Be("id-1");
        approval.RequestingAgentId.Should().Be("agent-1");
        approval.SecurityScope.Should().Be("scope-1");
    }

    [Fact]
    public void Approval_MissingId_ThrowsKeyNotFoundException()
    {
        Action act = () => AggregateReader.Approval(Parse("{}"));
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Approval_MissingInvocationId_ThrowsKeyNotFoundException()
    {
        // "id" is first, so a JSON with only "id" reaches the "invocationId"
        // read before any value object is deserialized.
        Action act = () => AggregateReader.Approval(Parse("""{"id":"id-1"}"""));
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Approval_MissingBindingDigest_ThrowsKeyNotFoundException()
    {
        var json = SerializeAndRemove(ValidApproval(), "bindingDigest");

        Action act = () => AggregateReader.Approval(json);
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Approval_MissingExpiresAt_ThrowsKeyNotFoundException()
    {
        var json = SerializeAndRemove(ValidApproval(), "expiresAt");

        Action act = () => AggregateReader.Approval(json);
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Approval_MissingCreatedAt_ThrowsKeyNotFoundException()
    {
        var json = SerializeAndRemove(ValidApproval(), "createdAt");

        Action act = () => AggregateReader.Approval(json);
        act.Should().Throw<KeyNotFoundException>();
    }

    // ===================================================================
    // Grant — these work with hand-written JSON because every property
    // before the one under test is a plain string.
    // ===================================================================

    [Fact]
    public void Grant_MissingIssuerId_ThrowsKeyNotFoundException()
    {
        Action act = () => AggregateReader.Grant(Parse("""{"id":"g-1"}"""));
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Grant_MissingOperationIds_ThrowsKeyNotFoundException()
    {
        var json = """{"id":"g","issuerId":"i","agentId":"a","securityScope":"s"}""";
        Action act = () => AggregateReader.Grant(Parse(json));
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Grant_MissingResourceScopes_ThrowsKeyNotFoundException()
    {
        var json = """{"id":"g","issuerId":"i","agentId":"a","securityScope":"s","operationIds":[]}""";
        Action act = () => AggregateReader.Grant(Parse(json));
        act.Should().Throw<KeyNotFoundException>();
    }

    // ===================================================================
    // Execution
    // ===================================================================

    [Fact]
    public void Execution_MissingId_ThrowsKeyNotFoundException()
    {
        Action act = () => AggregateReader.Execution(Parse("{}"));
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Execution_MissingStatus_ThrowsKeyNotFoundException()
    {
        var json = SerializeAndRemove(ValidExecution(), "status");

        Action act = () => AggregateReader.Execution(json);
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Execution_OmittingResponsePayloadAndStatusCode_DoesNotThrow()
    {
        var executionWithValues = ExecutionRecord.Restore(
            id: "e-1",
            invocationId: SampleInvocationId(),
            status: default,
            upstream: null,
            dispatched: null,
            responded: null,
            error: null,
            responsePayload: "{\"ok\":true}",
            responseStatusCode: 200);

        var json = SerializeAndRemove(
            executionWithValues,
            "responsePayload",
            "responseStatusCode");

        var execution = AggregateReader.Execution(json);

        execution.Id.Should().Be("e-1");
        execution.ResponsePayload.Should().BeNull();
        execution.ResponseStatusCode.Should().BeNull();
    }

    [Fact]
    public void Execution_ResponsePayloadPresent_IsRestored()
    {
        var withPayload = ExecutionRecord.Restore(
            id: "e-1",
            invocationId: SampleInvocationId(),
            status: default,
            upstream: null,
            dispatched: null,
            responded: null,
            error: null,
            responsePayload: "{\"ok\":true}",
            responseStatusCode: null);

        var execution = AggregateReader.Execution(Serialize(withPayload));

        execution.ResponsePayload.Should().Contain("ok");
    }

    [Fact]
    public void Execution_ResponseStatusCodePresent_IsRestored()
    {
        var withStatus = ExecutionRecord.Restore(
            id: "e-1",
            invocationId: SampleInvocationId(),
            status: default,
            upstream: null,
            dispatched: null,
            responded: null,
            error: null,
            responsePayload: null,
            responseStatusCode: 200);

        var execution = AggregateReader.Execution(Serialize(withStatus));

        execution.ResponseStatusCode.Should().Be(200);
    }

    [Fact]
    public void Execution_ResponsePayloadExplicitlyNull_ResultsInNullPayload()
    {
        // No removal — the fixture already has nulls for both fields.
        var execution = AggregateReader.Execution(Serialize(ValidExecution()));

        execution.ResponsePayload.Should().BeNull();
        execution.ResponseStatusCode.Should().BeNull();
    }
}