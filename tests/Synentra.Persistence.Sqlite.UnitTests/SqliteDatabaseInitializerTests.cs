using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using System.Data.Common;

namespace Synentra.Persistence.Sqlite.UnitTests;

public class SqliteDatabaseInitializerTests
{
    [Fact]
    public async Task EnsureDatabaseCreatedAsync_CreatesDatabaseAndAppliesSqlitePragmas()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"synentra-{Guid.NewGuid():N}.db");
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Pooling = false
        }.ToString();
        var commandLog = new StringWriter();
        var factory = new SqliteContextFactory(connectionString, commandLog);
        var initializer = new SqliteDatabaseInitializer(
            factory,
            NullLogger<SqliteDatabaseInitializer>.Instance);

        try
        {
            await initializer.EnsureDatabaseCreatedAsync();

            File.Exists(databasePath).Should().BeTrue();
            commandLog.ToString()
                .Should().Contain("PRAGMA journal_mode = WAL;")
                .And.Contain("PRAGMA synchronous = NORMAL;");
        }
        finally
        {
            commandLog.Dispose();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }

    private sealed class SqliteContextFactory(
        string connectionString,
        StringWriter commandLog) : IDbContextFactory<SqliteSynentraDbContext>
    {
        public SqliteSynentraDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<SqliteSynentraDbContext>()
                .UseSqlite(connectionString)
                .AddInterceptors(new CommandCaptureInterceptor(commandLog))
                .Options;

            return new SqliteSynentraDbContext(options);
        }

        public Task<SqliteSynentraDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }

    private sealed class CommandCaptureInterceptor(StringWriter commandLog) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            commandLog.WriteLine(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
