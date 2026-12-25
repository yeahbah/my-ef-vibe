using System.Collections;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Scripting.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MyEfVibe.Tests;

public sealed class GroupByEvalRewriteTests
{
    [Fact]
    public void ForEvaluation_groupby_tolist_does_not_insert_take()
    {
        const string snippet = "db.Users.GroupBy(u => u.Name).ToList()";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(GroupByUserDbContext));

        Assert.DoesNotContain(".Take(100)", normalized, StringComparison.Ordinal);
        Assert.Contains("GroupBy", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_groupby_select_does_not_cast_back_to_entity()
    {
        const string snippet =
            "db.Users.GroupBy(u => u.Name).Select(g => new { g.Key, Count = g.Count() }).ToList()";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(GroupByUserDbContext));

        Assert.DoesNotContain("IQueryable<global::MyEfVibe.Tests.GroupByUser>", normalized, StringComparison.Ordinal);
        Assert.Contains("g.Key", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public async Task EvaluateAsync_groupby_tolist_returns_groups()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = CreateSqliteContext(connection);
        var session = CreateSession(context);

        var result = await session.EvaluateAsync("db.Users.GroupBy(u => u.Name).ToList()");

        var groups = Assert.IsAssignableFrom<IEnumerable>(result).Cast<object>().ToArray();
        Assert.Equal(2, groups.Length);
    }

    [Fact]
    public async Task EvaluateAsync_groupby_select_projection_returns_counts()
    {
        await using var context = CreateContext();
        var session = CreateSession(context);

        var result = await session.EvaluateAsync(
            "db.Users.GroupBy(u => u.Name).Select(g => new { g.Key, Count = g.Count() }).ToList()");

        var rows = Assert.IsAssignableFrom<IEnumerable>(result).Cast<object>().ToArray();
        Assert.Equal(2, rows.Length);

        var rendered = rows.Select(static row => row.ToString() ?? string.Empty).ToArray();
        Assert.Contains(rendered, static text => text.Contains("Ada", StringComparison.Ordinal) && text.Contains("2", StringComparison.Ordinal));
        Assert.Contains(rendered, static text => text.Contains("Bob", StringComparison.Ordinal) && text.Contains("1", StringComparison.Ordinal));
    }

    private static GroupByUserDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<GroupByUserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new GroupByUserDbContext(options);
        context.Users.AddRange(
            new GroupByUser { Id = 1, Name = "Ada" },
            new GroupByUser { Id = 2, Name = "Ada" },
            new GroupByUser { Id = 3, Name = "Bob" });
        context.SaveChanges();
        return context;
    }

    private static GroupByUserDbContext CreateSqliteContext(Microsoft.Data.Sqlite.SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<GroupByUserDbContext>()
            .UseSqlite(connection)
            .Options;

        var context = new GroupByUserDbContext(options);
        context.Database.EnsureCreated();
        context.Users.AddRange(
            new GroupByUser { Id = 1, Name = "Ada" },
            new GroupByUser { Id = 2, Name = "Ada" },
            new GroupByUser { Id = 3, Name = "Bob" });
        context.SaveChanges();
        return context;
    }

    private static ScriptSession CreateSession(GroupByUserDbContext context)
    {
        var assemblyLoader = new InteractiveAssemblyLoader();
        assemblyLoader.RegisterDependency(typeof(GroupByUserDbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(DbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(ReplQueryableRuntime).Assembly);

        var workspaceAssemblyPaths = new[]
            {
                typeof(GroupByUserDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);

        return new ScriptSession(
            typeof(GroupByUserDbContext),
            context,
            workspaceAssemblyPaths,
            assemblyLoader);
    }
}

public sealed class GroupByUserDbContext(DbContextOptions<GroupByUserDbContext> options) : DbContext(options)
{
    public DbSet<GroupByUser> Users => Set<GroupByUser>();
}

public sealed class GroupByUser
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}
