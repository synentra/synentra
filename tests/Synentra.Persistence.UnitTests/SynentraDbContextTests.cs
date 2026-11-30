using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Synentra.Persistence.Entities;
using System.Reflection;

namespace Synentra.Persistence.UnitTests;

public class VersionedTestEntity
{
    public int Id { get; set; }
    public long Version { get; set; }
}

public class NullableVersionEntity
{
    public int Id { get; set; }
    public long? Version { get; set; }
}

public class NoVersionEntity
{
    public int Id { get; set; }
}

public class TestSynentraDbContext : SynentraDbContext
{
    public TestSynentraDbContext(DbContextOptions options) : base(options) { }

    public DbSet<VersionedTestEntity> VersionedTestEntities { get; set; } = null!;
    public DbSet<NullableVersionEntity> NullableVersionEntities { get; set; } = null!;
    public DbSet<NoVersionEntity> NoVersionEntities { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<VersionedTestEntity>();
        builder.Entity<NullableVersionEntity>();
        builder.Entity<NoVersionEntity>();
    }
}

public class SynentraDbContextTests
{
    private static TestSynentraDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TestSynentraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TestSynentraDbContext(options);
    }

    [Fact]
    public void OnModelCreating_IncludesAllDbSetEntitiesFromBaseContext()
    {
        using var context = CreateContext();
        var model = context.Model;

        var dbSetProperties = typeof(SynentraDbContext)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType.IsGenericType &&
                        p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>));

        foreach (var prop in dbSetProperties)
        {
            var entityType = prop.PropertyType.GetGenericArguments()[0];
            model.FindEntityType(entityType)
                .Should().NotBeNull($"because {entityType.Name} is exposed as a DbSet on {nameof(SynentraDbContext)}");
        }
    }

    [Fact]
    public void SaveChanges_IncrementsVersion_OnAddedEntity()
    {
        using var context = CreateContext();
        var entity = new VersionedTestEntity { Version = 0 };
        context.VersionedTestEntities.Add(entity);

        context.SaveChanges();

        entity.Version.Should().Be(1);
    }

    [Fact]
    public void SaveChanges_IncrementsVersion_OnModifiedEntity()
    {
        using var context = CreateContext();
        var entity = new VersionedTestEntity { Version = 0 };
        context.VersionedTestEntities.Add(entity);
        context.SaveChanges(); // Version -> 1

        entity.Version = 5;
        context.SaveChanges(); // Version -> 6

        entity.Version.Should().Be(6);
    }

    [Fact]
    public void SaveChanges_IncrementsVersion_ForMultipleEntriesInOneCall()
    {
        using var context = CreateContext();
        var a = new VersionedTestEntity { Version = 10 };
        var b = new VersionedTestEntity { Version = 20 };
        context.VersionedTestEntities.AddRange(a, b);

        context.SaveChanges();

        a.Version.Should().Be(11);
        b.Version.Should().Be(21);
    }

    [Fact]
    public void SaveChanges_IncrementsVersion_WhenVersionIsNull()
    {
        using var context = CreateContext();
        var entity = new NullableVersionEntity { Version = null };
        context.NullableVersionEntities.Add(entity);

        context.SaveChanges();

        entity.Version.Should().Be(1);
    }

    [Fact]
    public void SaveChanges_DoesNotThrow_WhenEntityHasNoVersionProperty()
    {
        using var context = CreateContext();
        context.NoVersionEntities.Add(new NoVersionEntity());

        context.Invoking(c => c.SaveChanges()).Should().NotThrow();
    }

    [Fact]
    public void SaveChanges_ThrowsOverflow_WhenVersionOverflows()
    {
        using var context = CreateContext();
        var entity = new VersionedTestEntity { Version = long.MaxValue };
        context.VersionedTestEntities.Add(entity);

        context.Invoking(c => c.SaveChanges())
            .Should().Throw<OverflowException>();
    }

    [Fact]
    public async Task SaveChangesAsync_IncrementsVersion_OnAddedEntity()
    {
        using var context = CreateContext();
        var entity = new VersionedTestEntity { Version = 0 };
        context.VersionedTestEntities.Add(entity);

        await context.SaveChangesAsync();

        entity.Version.Should().Be(1);
    }

    [Fact]
    public async Task SaveChangesAsync_IncrementsVersion_OnModifiedEntity()
    {
        using var context = CreateContext();
        var entity = new VersionedTestEntity { Version = 0 };
        context.VersionedTestEntities.Add(entity);
        await context.SaveChangesAsync(); // Version -> 1

        entity.Version = 5;
        await context.SaveChangesAsync(); // Version -> 6

        entity.Version.Should().Be(6);
    }

    [Fact]
    public async Task SaveChangesAsync_ThrowsOverflow_WhenVersionOverflows()
    {
        using var context = CreateContext();
        var entity = new VersionedTestEntity { Version = long.MaxValue };
        context.VersionedTestEntities.Add(entity);

        await context.Invoking(c => c.SaveChangesAsync())
            .Should().ThrowAsync<OverflowException>();
    }

    [Fact]
    public void SaveChanges_Throws_WhenAuditEntityIsModified()
    {
        using var context = CreateContext();
        var audit = new AuditEntity();
        context.Attach(audit);
        context.Entry(audit).State = EntityState.Modified;

        context.Invoking(c => c.SaveChanges())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Audit entries are append-only.");
    }

    [Fact]
    public void SaveChanges_Throws_WhenAuditEntityIsDeleted()
    {
        using var context = CreateContext();
        var audit = new AuditEntity();
        context.Attach(audit);
        context.Entry(audit).State = EntityState.Deleted;

        context.Invoking(c => c.SaveChanges())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Audit entries are append-only.");
    }

    [Fact]
    public void SaveChanges_DoesNotThrowAppendOnly_WhenAuditEntityIsAdded()
    {
        using var context = CreateContext();
        var audit = new AuditEntity();
        context.Attach(audit);
        context.Entry(audit).State = EntityState.Added;

        // We only assert that the append-only guard does not fire.
        // Any other exception (e.g. from the in-memory store) is irrelevant here.
        context.Invoking(c => c.SaveChanges())
            .Should().NotThrow<InvalidOperationException>(
                because: "newly added audit entries are allowed");
    }

    [Fact]
    public void SaveChanges_DoesNotThrowAppendOnly_WhenAuditEntityIsUnchanged()
    {
        using var context = CreateContext();
        var audit = new AuditEntity();
        context.Attach(audit); // state = Unchanged

        context.Invoking(c => c.SaveChanges())
            .Should().NotThrow<InvalidOperationException>();
    }

    [Fact]
    public async Task SaveChangesAsync_Throws_WhenAuditEntityIsModified()
    {
        using var context = CreateContext();
        var audit = new AuditEntity();
        context.Attach(audit);
        context.Entry(audit).State = EntityState.Modified;

        await context.Invoking(c => c.SaveChangesAsync())
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Audit entries are append-only.");
    }

    [Fact]
    public async Task SaveChangesAsync_Throws_WhenAuditEntityIsDeleted()
    {
        using var context = CreateContext();
        var audit = new AuditEntity();
        context.Attach(audit);
        context.Entry(audit).State = EntityState.Deleted;

        await context.Invoking(c => c.SaveChangesAsync())
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Audit entries are append-only.");
    }

    [Fact]
    public async Task SaveChangesAsync_DoesNotThrowAppendOnly_WhenAuditEntityIsAdded()
    {
        using var context = CreateContext();
        var audit = new AuditEntity();
        context.Attach(audit);
        context.Entry(audit).State = EntityState.Added;

        await context.Invoking(c => c.SaveChangesAsync())
            .Should().NotThrowAsync<InvalidOperationException>(
                because: "newly added audit entries are allowed");
    }
}