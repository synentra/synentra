using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Synentra.Persistence.UnitTests;

public class AdapterTestDbContext : SynentraDbContext
{
    public AdapterTestDbContext(DbContextOptions<AdapterTestDbContext> options) : base(options) { }
}

public class OtherAdapterTestDbContext : SynentraDbContext
{
    public OtherAdapterTestDbContext(DbContextOptions<OtherAdapterTestDbContext> options) : base(options) { }
}

/// <summary>
/// Spy implementation of IDbContextFactory&lt;TContext&gt; that records
/// calls and returns whatever the supplied delegate produces.
/// </summary>
public class FakeDbContextFactory<TContext> : IDbContextFactory<TContext>
    where TContext : SynentraDbContext
{
    private readonly Func<TContext> _create;

    public FakeDbContextFactory(Func<TContext> create) => _create = create;

    public int SyncCallCount { get; private set; }
    public int AsyncCallCount { get; private set; }
    public CancellationToken LastCancellationToken { get; private set; }

    public TContext CreateDbContext()
    {
        SyncCallCount++;
        return _create();
    }

    public Task<TContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        AsyncCallCount++;
        LastCancellationToken = cancellationToken;
        return Task.FromResult(_create());
    }
}

// ---------------------------------------------------------------------------
// Tests
// ---------------------------------------------------------------------------

public class SynentraDbContextFactoryAdapterTests
{
    private static DbContextOptions<AdapterTestDbContext> Options() =>
        new DbContextOptionsBuilder<AdapterTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

    private static FakeDbContextFactory<AdapterTestDbContext> FactoryReturning(AdapterTestDbContext ctx) =>
        new(() => ctx);

    // -----------------------------------------------------------------------
    // Type / shape
    // -----------------------------------------------------------------------

    [Fact]
    public void Implements_IDbContextFactoryOfSynentraDbContext()
    {
        typeof(SynentraDbContextFactoryAdapter<AdapterTestDbContext>)
            .Should().Implement<IDbContextFactory<SynentraDbContext>>();
    }

    [Fact]
    public void IsSealed()
    {
        typeof(SynentraDbContextFactoryAdapter<AdapterTestDbContext>)
            .IsSealed.Should().BeTrue();
    }

    // -----------------------------------------------------------------------
    // CreateDbContext (sync)
    // -----------------------------------------------------------------------

    [Fact]
    public void CreateDbContext_DelegatesToInner_ExactlyOnce()
    {
        var expected = new AdapterTestDbContext(Options());
        var inner = FactoryReturning(expected);
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        adapter.CreateDbContext();

        inner.SyncCallCount.Should().Be(1);
        inner.AsyncCallCount.Should().Be(0);
    }

    [Fact]
    public void CreateDbContext_ReturnsTheSameInstanceAsInner()
    {
        var expected = new AdapterTestDbContext(Options());
        var inner = FactoryReturning(expected);
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        adapter.CreateDbContext().Should().BeSameAs(expected);
    }

    [Fact]
    public void CreateDbContext_ReturnsNonNullInstance()
    {
        var inner = FactoryReturning(new AdapterTestDbContext(Options()));
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        adapter.CreateDbContext().Should().NotBeNull();
    }

    [Fact]
    public void CreateDbContext_CalledMultipleTimes_DelegatesEveryTime_AndReturnsFreshInstances()
    {
        var callIndex = 0;
        var inner = new FakeDbContextFactory<AdapterTestDbContext>(() =>
        {
            callIndex++;
            return new AdapterTestDbContext(Options());
        });
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        var a = adapter.CreateDbContext();
        var b = adapter.CreateDbContext();

        inner.SyncCallCount.Should().Be(2);
        a.Should().NotBeSameAs(b);
    }

    [Fact]
    public void CreateDbContext_WhenInnerThrows_PropagatesException()
    {
        var inner = new FakeDbContextFactory<AdapterTestDbContext>(
            () => throw new InvalidOperationException("boom"));
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        adapter.Invoking(a => a.CreateDbContext())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("boom");
    }

    // -----------------------------------------------------------------------
    // CreateDbContextAsync (async)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task CreateDbContextAsync_DelegatesToInner_ExactlyOnce()
    {
        var expected = new AdapterTestDbContext(Options());
        var inner = FactoryReturning(expected);
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        await adapter.CreateDbContextAsync();

        inner.AsyncCallCount.Should().Be(1);
        inner.SyncCallCount.Should().Be(0);
    }

    [Fact]
    public async Task CreateDbContextAsync_ReturnsTheSameInstanceAsInner()
    {
        var expected = new AdapterTestDbContext(Options());
        var inner = FactoryReturning(expected);
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        var result = await adapter.CreateDbContextAsync();

        result.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task CreateDbContextAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var inner = FactoryReturning(new AdapterTestDbContext(Options()));
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        await adapter.CreateDbContextAsync(cts.Token);

        inner.LastCancellationToken.Should().Be(cts.Token);
    }

    [Fact]
    public async Task CreateDbContextAsync_WithOmittedToken_ForwardsNone()
    {
        var inner = FactoryReturning(new AdapterTestDbContext(Options()));
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        await adapter.CreateDbContextAsync();

        inner.LastCancellationToken.Should().Be(CancellationToken.None);
    }

    [Fact]
    public async Task CreateDbContextAsync_WithAlreadyCancelledToken_StillDelegates()
    {
        // The adapter has no cancellation logic of its own — it forwards the
        // token verbatim. Cancellation is the inner factory's responsibility.
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var inner = FactoryReturning(new AdapterTestDbContext(Options()));
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        await adapter.CreateDbContextAsync(cts.Token);

        inner.AsyncCallCount.Should().Be(1);
        inner.LastCancellationToken.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task CreateDbContextAsync_WhenInnerThrows_PropagatesException()
    {
        var inner = new FakeDbContextFactory<AdapterTestDbContext>(
            () => throw new InvalidOperationException("boom"));
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        await adapter.Invoking(a => a.CreateDbContextAsync())
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("boom");
    }

    // -----------------------------------------------------------------------
    // Behaviour via the interface
    // -----------------------------------------------------------------------

    [Fact]
    public async Task CanBeConsumedVia_IDbContextFactoryOfSynentraDbContext()
    {
        var expected = new AdapterTestDbContext(Options());
        var inner = FactoryReturning(expected);
        IDbContextFactory<SynentraDbContext> factory =
            new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        var sync = factory.CreateDbContext();
        var async_ = await factory.CreateDbContextAsync();

        sync.Should().BeSameAs(expected);
        async_.Should().BeSameAs(expected);
    }

    [Fact]
    public void Adapter_WithDerivedTContext_ReturnsSynentraDbContextAssignableInstance()
    {
        var inner = FactoryReturning(new AdapterTestDbContext(Options()));
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(inner);

        SynentraDbContext ctx = adapter.CreateDbContext();

        ctx.Should().BeOfType<AdapterTestDbContext>();
    }

    // -----------------------------------------------------------------------
    // Constructor contract
    // -----------------------------------------------------------------------

    [Fact]
    public void Constructor_AcceptsNullInner_ButFailsOnFirstUse()
    {
        // The adapter does not guard the primary-constructor parameter, so the
        // null surfaces on the first delegation as a NullReferenceException.
        // This test pins that behavior so it is deliberate, not accidental.
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(null!);

        adapter.Invoking(a => a.CreateDbContext())
            .Should().Throw<NullReferenceException>();
    }

    [Fact]
    public async Task Constructor_AcceptsNullInner_ButCreateDbContextAsyncFailsOnFirstUse()
    {
        var adapter = new SynentraDbContextFactoryAdapter<AdapterTestDbContext>(null!);

        await adapter.Invoking(a => a.CreateDbContextAsync())
            .Should().ThrowAsync<NullReferenceException>();
    }

    // -----------------------------------------------------------------------
    // Generic type constraints (compile-time sanity; asserted by construction)
    // -----------------------------------------------------------------------

    [Fact]
    public void AdapterIsGenericOver_SynentraDbContextSubclasses()
    {
        // The where-clause `where TContext : SynentraDbContext` is enforced by
        // the compiler; this test merely documents that any SynentraDbContext
        // subtype can be used with the adapter.
        var inner = new FakeDbContextFactory<OtherAdapterTestDbContext>(
            () => new OtherAdapterTestDbContext(
                new DbContextOptionsBuilder<OtherAdapterTestDbContext>()
                    .UseInMemoryDatabase(Guid.NewGuid().ToString())
                    .Options));

        var adapter = new SynentraDbContextFactoryAdapter<OtherAdapterTestDbContext>(inner);

        adapter.CreateDbContext().Should().BeOfType<OtherAdapterTestDbContext>();
    }
}