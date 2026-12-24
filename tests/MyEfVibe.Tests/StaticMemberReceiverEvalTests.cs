using System.Collections;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Scripting.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MyEfVibe.Tests;

public sealed class StaticMemberReceiverEvalTests
{
    [Fact]
    public void ForEvaluation_async_datetime_filter_preserves_DateTimeUtcNow()
    {
        const string snippet = "await db.Users.Where(u => u.CreatedAt < DateTime.UtcNow).ToListAsync();";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(StaticMemberUserDbContext));

        Assert.Contains("DateTime.UtcNow", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("DateTime.UtcNow.UtcNow", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_include_datetime_filter_preserves_DateTimeUtcNow()
    {
        const string snippet = "db.Users.Include(u => u).Where(u => u.CreatedAt < DateTime.UtcNow).ToList();";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(StaticMemberUserDbContext));

        Assert.Contains("DateTime.UtcNow", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("DateTime.UtcNow.UtcNow", normalized, StringComparison.Ordinal);
    }

    [Fact]
    public void ForEvaluation_query_comprehension_datetime_filter_preserves_DateTimeUtcNow()
    {
        const string snippet = """
                               from user in db.Users
                               where user.CreatedAt < DateTime.UtcNow
                               select user
                               """;

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(StaticMemberUserDbContext));

        Assert.Contains("DateTime.UtcNow", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("DateTime.UtcNow.UtcNow", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public async Task EvaluateAsync_async_datetime_filter_returns_matching_rows()
    {
        var options = new DbContextOptionsBuilder<StaticMemberUserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        await using var context = new StaticMemberUserDbContext(options);
        context.Users.AddRange(
            new StaticMemberUser { Id = 1, Name = "past", CreatedAt = DateTime.UtcNow.AddDays(-1) },
            new StaticMemberUser { Id = 2, Name = "future", CreatedAt = DateTime.UtcNow.AddDays(1) });
        await context.SaveChangesAsync();

        using var assemblyLoader = new InteractiveAssemblyLoader();
        assemblyLoader.RegisterDependency(typeof(StaticMemberUserDbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(DbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(ReplQueryableRuntime).Assembly);

        var workspaceAssemblyPaths = new[]
            {
                typeof(StaticMemberUserDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);

        var session = new ScriptSession(
            typeof(StaticMemberUserDbContext),
            context,
            workspaceAssemblyPaths,
            assemblyLoader);

        var result = await session.EvaluateAsync(
            "await db.Users.Where(u => u.CreatedAt < DateTime.UtcNow).ToListAsync();");

        var users = Assert.IsAssignableFrom<IEnumerable>(result).Cast<StaticMemberUser>().ToArray();
        Assert.Single(users);
        Assert.Equal(1, users[0].Id);
    }

    [Fact]
    public async Task EvaluateAsync_async_guid_filter_returns_matching_rows()
    {
        var options = new DbContextOptionsBuilder<StaticMemberUserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var matchingGuid = Guid.NewGuid();

        await using var context = new StaticMemberUserDbContext(options);
        context.Users.AddRange(
            new StaticMemberUser { Id = 1, Name = "match", RowGuid = matchingGuid },
            new StaticMemberUser { Id = 2, Name = "other", RowGuid = Guid.NewGuid() });
        await context.SaveChangesAsync();

        using var assemblyLoader = new InteractiveAssemblyLoader();
        assemblyLoader.RegisterDependency(typeof(StaticMemberUserDbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(DbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(ReplQueryableRuntime).Assembly);

        var workspaceAssemblyPaths = new[]
            {
                typeof(StaticMemberUserDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);

        var session = new ScriptSession(
            typeof(StaticMemberUserDbContext),
            context,
            workspaceAssemblyPaths,
            assemblyLoader);

        var result = await session.EvaluateAsync(
            "await db.Users.Where(u => u.RowGuid != Guid.Empty).ToListAsync();");

        var users = Assert.IsAssignableFrom<IEnumerable>(result).Cast<StaticMemberUser>().ToArray();
        Assert.Equal(2, users.Length);
    }
}

public sealed class StaticMemberUserDbContext(DbContextOptions<StaticMemberUserDbContext> options)
    : DbContext(options)
{
    public DbSet<StaticMemberUser> Users => Set<StaticMemberUser>();
}

public sealed class StaticMemberUser
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public Guid RowGuid { get; set; }
}
