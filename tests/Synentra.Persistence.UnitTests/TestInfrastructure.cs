using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Synentra.Persistence;

namespace Synentra.Persistence.UnitTests;

internal sealed class TestDbContext(DbContextOptions options) : SynentraDbContext(options);

internal static class TestDatabase
{
    public static TestDbContext Create(string? name = null)
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(name ?? Guid.NewGuid().ToString())
            .Options;
        return new TestDbContext(options);
    }

    public static IDbContextFactory<TestDbContext> Factory(string? name = null)
        => new TestDbContextFactory(name ?? Guid.NewGuid().ToString());
}

internal sealed class TestDbContextFactory(string name) : IDbContextFactory<TestDbContext>
{
    public TestDbContext CreateDbContext() => TestDatabase.Create(name);
    public Task<TestDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(TestDatabase.Create(name));
}

internal static class TestProtection
{
    public static IDataProtectionProvider Provider()
        => DataProtectionProvider.Create("Synentra.Persistence.UnitTests");
}
