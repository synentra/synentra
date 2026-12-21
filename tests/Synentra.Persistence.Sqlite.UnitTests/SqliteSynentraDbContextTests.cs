using Microsoft.EntityFrameworkCore;

namespace Synentra.Persistence.Sqlite.UnitTests;

public class SqliteSynentraDbContextTests
{
    [Fact]
    public void Constructor_UsesProvidedSqliteOptions()
    {
        var options = new DbContextOptionsBuilder<SqliteSynentraDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;

        using var context = new SqliteSynentraDbContext(options);

        context.Database.ProviderName.Should().Be("Microsoft.EntityFrameworkCore.Sqlite");
    }
}
