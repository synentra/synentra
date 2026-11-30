using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Synentra.Application.Common.Versioning;
using Synentra.Persistence.Entities;
using System.Data;

namespace Synentra.Persistence.UnitTests;

public class TrivialTestEntity
{
    public int Id { get; set; }
}

/// <summary>
/// Minimal test context. Bypasses the production model configuration
/// (which is targeted at the real DB provider) and exposes only a trivial
/// entity so SQLite has something to create. This keeps the initializer
/// tests focused on orchestration logic rather than provider-specific
/// schema generation.
/// </summary>
public class InitializerTestDbContext : SynentraDbContext
{
    public InitializerTestDbContext(DbContextOptions<InitializerTestDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Skip base implementation - we don't need production configurations.
        // DbSet properties on the base class are auto-discovered by convention,
        // so explicitly ignore every production entity type.
        var productionNamespace = typeof(ActiveManifestEntity).Namespace!;
        foreach (var type in typeof(SynentraDbContext).Assembly.GetTypes()
            .Where(t => t.Namespace == productionNamespace && t.IsClass && !t.IsAbstract))
        {
            builder.Ignore(type);
        }

        builder.Entity<TrivialTestEntity>().HasKey(e => e.Id);
    }
}

public class InitializerTestDbContextFactory : IDbContextFactory<InitializerTestDbContext>
{
    private readonly SqliteConnection _connection;

    public InitializerTestDbContextFactory(SqliteConnection connection) => _connection = connection;

    public CancellationToken LastToken { get; private set; } = CancellationToken.None;
    public int CallCount { get; private set; }

    public InitializerTestDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<InitializerTestDbContext>()
            .UseSqlite(_connection)
            .Options);

    public Task<InitializerTestDbContext> CreateDbContextAsync(CancellationToken ct = default)
    {
        CallCount++;
        LastToken = ct;
        return Task.FromResult(CreateDbContext());
    }
}

public class TestDatabaseInitializer : BaseDatabaseInitializer<InitializerTestDbContext>
{
    public const string ProviderNameValue = "TestProvider";

    public TestDatabaseInitializer(
        IDbContextFactory<InitializerTestDbContext> factory,
        ILogger logger)
        : base(factory, logger) { }

    protected override string GetProviderName() => ProviderNameValue;

    // Expose protected fields for tests
    public IDbContextFactory<InitializerTestDbContext> ExposedContextFactory => ContextFactory;
    public ILogger ExposedLogger => Logger;
}

public sealed class CapturingLogger : ILogger
{
    public sealed record Entry(LogLevel Level, string Message, Exception? Exception);

    public List<Entry> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
        Exception? exception, Func<TState, Exception?, string> formatter)
        => Entries.Add(new Entry(logLevel, formatter(state, exception), exception));
}

public sealed class SqliteInMemoryFixture : IDisposable
{
    public SqliteConnection Connection { get; }
    public InitializerTestDbContextFactory Factory { get; }

    public SqliteInMemoryFixture()
    {
        // Keep the connection open so the in-memory database survives across
        // the multiple DbContext instances the initializer creates.
        Connection = new SqliteConnection("DataSource=:memory:");
        Connection.Open();
        Factory = new InitializerTestDbContextFactory(Connection);
    }

    public void Dispose() => Connection.Dispose();
}

// ---------------------------------------------------------------------------
// Tests
// ---------------------------------------------------------------------------

public class BaseDatabaseInitializerTests
{
    private static (SqliteInMemoryFixture fixture, TestDatabaseInitializer initializer, CapturingLogger logger) Create()
    {
        var fixture = new SqliteInMemoryFixture();
        var logger = new CapturingLogger();
        var initializer = new TestDatabaseInitializer(fixture.Factory, logger);
        return (fixture, initializer, logger);
    }

    // -----------------------------------------------------------------------
    // Constructor
    // -----------------------------------------------------------------------

    [Fact]
    public void Constructor_StoresContextFactory()
    {
        var (fixture, initializer, _) = Create();
        using var _f = fixture;

        initializer.ExposedContextFactory.Should().BeSameAs(fixture.Factory);
    }

    [Fact]
    public void Constructor_StoresLogger()
    {
        var (fixture, initializer, logger) = Create();
        using var _f = fixture;

        initializer.ExposedLogger.Should().BeSameAs(logger);
    }

    // -----------------------------------------------------------------------
    // First-run / repeat-run behavior
    // -----------------------------------------------------------------------

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_WhenDatabaseDoesNotExist_LogsCreated()
    {
        var (fixture, initializer, logger) = Create();
        using var _f = fixture;

        await initializer.EnsureDatabaseCreatedAsync();

        logger.Entries.Should().ContainSingle(e =>
            e.Level == LogLevel.Information &&
            e.Message.Contains("created successfully"));
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_LogMessage_IncludesProviderName()
    {
        var (fixture, initializer, logger) = Create();
        using var _f = fixture;

        await initializer.EnsureDatabaseCreatedAsync();

        logger.Entries.Should().Contain(e =>
            e.Message.Contains(TestDatabaseInitializer.ProviderNameValue));
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_LogsOnlyAtInformationLevel()
    {
        var (fixture, initializer, logger) = Create();
        using var _f = fixture;

        await initializer.EnsureDatabaseCreatedAsync();

        logger.Entries.Should().OnlyContain(e => e.Level == LogLevel.Information);
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_DoesNotLogWhenAnErrorOccurs()
    {
        var logger = new CapturingLogger();
        var initializer = new TestDatabaseInitializer(new FailingFactory(), logger);

        try { await initializer.EnsureDatabaseCreatedAsync(); }
        catch { /* expected */ }

        logger.Entries.Should().BeEmpty(
            because: "the exception is thrown before any success log is written");
    }

    // -----------------------------------------------------------------------
    // Compatibility table - existing supported version
    // -----------------------------------------------------------------------

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_WhenCompatibilityVersionIsCurrent_DoesNotThrow()
    {
        var (fixture, initializer, _) = Create();
        using var _f = fixture;

        await SeedCompatibilityVersionAsync(fixture, CompatibilityPolicy.CurrentPersistenceSchemaVersion);

        await initializer.Invoking(i => i.EnsureDatabaseCreatedAsync())
            .Should().NotThrowAsync();
    }

    // -----------------------------------------------------------------------
    // Compatibility table - existing unsupported version
    // -----------------------------------------------------------------------

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_WhenCompatibilityVersionIsUnsupported_WrapsInvalidOperation()
    {
        var (fixture, initializer, _) = Create();
        using var _f = fixture;

        // A value virtually guaranteed to be outside any supported range.
        await SeedCompatibilityVersionAsync(fixture, int.MaxValue);

        var ex = await initializer.Invoking(i => i.EnsureDatabaseCreatedAsync())
            .Should().ThrowAsync<Exception>()
            .WithMessage("An error occurred while initializing the database.");

        ex.And.InnerException.Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().Contain("Unsupported persistence schema version");
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_UnsupportedVersionMessage_IncludesActualAndExpectedVersions()
    {
        var (fixture, initializer, _) = Create();
        using var _f = fixture;

        await SeedCompatibilityVersionAsync(fixture, int.MaxValue);

        var ex = await initializer.Invoking(i => i.EnsureDatabaseCreatedAsync())
            .Should().ThrowAsync<Exception>();

        ex.And.InnerException!.Message.Should()
            .Contain(int.MaxValue.ToString())
            .And.Contain(CompatibilityPolicy.CurrentPersistenceSchemaVersion.ToString());
    }

    // -----------------------------------------------------------------------
    // Error handling
    // -----------------------------------------------------------------------

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_WhenContextFactoryThrows_WrapsWithExpectedMessage()
    {
        var initializer = new TestDatabaseInitializer(new FailingFactory(), new CapturingLogger());

        await initializer.Invoking(i => i.EnsureDatabaseCreatedAsync())
            .Should().ThrowAsync<Exception>()
            .WithMessage("An error occurred while initializing the database.");
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_WhenContextFactoryThrows_PreservesInnerException()
    {
        var original = new InvalidOperationException("original failure");
        var initializer = new TestDatabaseInitializer(new FailingFactory(original), new CapturingLogger());

        var ex = await initializer.Invoking(i => i.EnsureDatabaseCreatedAsync())
            .Should().ThrowAsync<Exception>();

        ex.And.InnerException.Should().BeSameAs(original);
    }

    // -----------------------------------------------------------------------
    // Cancellation token forwarding
    // -----------------------------------------------------------------------

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_ForwardsCancellationTokenToFactory()
    {
        var (fixture, initializer, _) = Create();
        using var _f = fixture;
        using var cts = new CancellationTokenSource();

        await initializer.EnsureDatabaseCreatedAsync(cts.Token);

        fixture.Factory.LastToken.Should().Be(cts.Token);
    }

    [Fact]
    public async Task EnsureDatabaseCreatedAsync_DefaultCancellationTokenIsNone()
    {
        var (fixture, initializer, _) = Create();
        using var _f = fixture;

        await initializer.EnsureDatabaseCreatedAsync();

        fixture.Factory.LastToken.Should().Be(CancellationToken.None);
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private static async Task SeedCompatibilityVersionAsync(SqliteInMemoryFixture fixture, int version)
    {
        await using var ctx = await fixture.Factory.CreateDbContextAsync();
        await ctx.Database.EnsureCreatedAsync();
        await ctx.Database.ExecuteSqlRawAsync(
            "CREATE TABLE IF NOT EXISTS synentra_compatibility (id INTEGER PRIMARY KEY, schema_version INTEGER NOT NULL)");
        await ctx.Database.ExecuteSqlRawAsync(
            $"INSERT OR REPLACE INTO synentra_compatibility (id, schema_version) VALUES (1, {version})");
    }

    private static async Task<int> ReadCompatibilityVersionAsync(SqliteInMemoryFixture fixture)
    {
        await using var ctx = await fixture.Factory.CreateDbContextAsync();
        var conn = ctx.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT schema_version FROM synentra_compatibility WHERE id = 1";
        var raw = await cmd.ExecuteScalarAsync();
        raw.Should().NotBeNull();
        return Convert.ToInt32(raw);
    }

    private static async Task<int> CountCompatibilityRowsAsync(SqliteInMemoryFixture fixture)
    {
        await using var ctx = await fixture.Factory.CreateDbContextAsync();
        var conn = ctx.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM synentra_compatibility";
        var raw = await cmd.ExecuteScalarAsync();
        return Convert.ToInt32(raw);
    }

    // -----------------------------------------------------------------------
    // Failing factory
    // -----------------------------------------------------------------------

    private sealed class FailingFactory : IDbContextFactory<InitializerTestDbContext>
    {
        private readonly Exception _exception;

        public FailingFactory(Exception? exception = null)
            => _exception = exception ?? new InvalidOperationException("boom");

        public InitializerTestDbContext CreateDbContext() => throw _exception;

        public Task<InitializerTestDbContext> CreateDbContextAsync(CancellationToken ct = default)
            => throw _exception;
    }
}