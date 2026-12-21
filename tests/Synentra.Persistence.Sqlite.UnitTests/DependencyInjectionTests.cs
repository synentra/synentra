using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Synentra.Persistence;
using Synentra.Persistence.Sqlite;

namespace Synentra.Persistence.Sqlite.UnitTests;

public class DependencyInjectionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddSynentraSqlite_EmptyConnectionString_ThrowsArgumentException(string? connectionString)
    {
        var services = new ServiceCollection();

        var act = () => services.AddSynentraSqlite(connectionString!);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task AddSynentraSqlite_RegistersInitializerAndContextFactories()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        var returnedServices = services.AddSynentraSqlite("Data Source=:memory:");

        returnedServices.Should().BeSameAs(services);
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IDatabaseInitializer))
            .Which.Lifetime.Should().Be(ServiceLifetime.Scoped);
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IDbContextFactory<SqliteSynentraDbContext>));
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IDbContextFactory<SynentraDbContext>))
            .Which.Lifetime.Should().Be(ServiceLifetime.Scoped);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>()
            .Should().BeOfType<SqliteDatabaseInitializer>();

        var sqliteFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<SqliteSynentraDbContext>>();
        await using var sqliteContext = await sqliteFactory.CreateDbContextAsync();
        sqliteContext.Database.ProviderName.Should().Be("Microsoft.EntityFrameworkCore.Sqlite");
        new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(sqliteContext.Database.GetConnectionString())
            .DefaultTimeout.Should().Be(30);

        var synentraFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<SynentraDbContext>>();
        using var adaptedContext = synentraFactory.CreateDbContext();
        adaptedContext.Should().BeOfType<SqliteSynentraDbContext>();
    }
}
