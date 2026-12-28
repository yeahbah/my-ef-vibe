using System.Collections;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Scripting.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MyEfVibe.Tests;

public sealed class ChainedWhereEvalTests
{
    [Fact]
    public void ForEvaluation_chained_where_keeps_typed_predicates()
    {
        const string snippet =
            "db.Items.Where(item => item.Color == \"Red\").Where(item => item.Price > 10).ToList()";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(ChainedWhereDbContext));

        Assert.Contains("ReplQueryableRuntime.Where<", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("ReplQueryableRuntime.Where(", normalized, StringComparison.Ordinal);
        Assert.Equal(2, CountOccurrences(normalized, "ReplQueryableRuntime.Where<"));
    }

    [Fact]
    public async Task EvaluateAsync_chained_where_returns_matching_rows()
    {
        var result = await EvaluateAsync(
            "db.Items.Where(item => item.Color == \"Red\").Where(item => item.Price > 10).ToList()");

        var rows = Assert.IsAssignableFrom<IEnumerable>(result).Cast<ChainedWhereItem>().ToList();
        Assert.Single(rows);
        Assert.Equal(1, rows[0].Id);
    }

    [Fact]
    public async Task EvaluateAsync_where_after_orderby_returns_matching_rows()
    {
        var result = await EvaluateAsync(
            "db.Items.OrderBy(item => item.Name).Where(item => item.Id > 1).ToList()");

        var rows = Assert.IsAssignableFrom<IEnumerable>(result).Cast<ChainedWhereItem>().ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(["Mountain", "Pump"], rows.Select(static row => row.Name).OrderBy(static name => name).ToArray());
    }

    [Fact]
    public async Task EvaluateAsync_scalar_select_then_where_returns_matching_values()
    {
        var result = await EvaluateAsync(
            "db.Items.Select(item => item.Name).Where(name => name.Length > 4).ToList()");

        var rows = Assert.IsAssignableFrom<IEnumerable>(result).Cast<string>().ToList();
        Assert.Equal(["Mountain"], rows);
    }

    private static async Task<object?> EvaluateAsync(string snippet)
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"chained-where-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<ChainedWhereDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        await using var context = new ChainedWhereDbContext(options);
        await context.Database.EnsureCreatedAsync();
        context.Items.AddRange(
            new ChainedWhereItem { Id = 1, Name = "Road", Color = "Red", Price = 20 },
            new ChainedWhereItem { Id = 2, Name = "Mountain", Color = "Blue", Price = 30 },
            new ChainedWhereItem { Id = 3, Name = "Pump", Color = "Red", Price = 5 });
        await context.SaveChangesAsync();

        using var assemblyLoader = new InteractiveAssemblyLoader();
        assemblyLoader.RegisterDependency(typeof(ChainedWhereDbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(DbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(ReplQueryableRuntime).Assembly);

        var workspaceAssemblyPaths = new[]
            {
                typeof(ChainedWhereDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location,
                typeof(SqliteDbContextOptionsBuilderExtensions).Assembly.Location
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);

        var session = new ScriptSession(
            typeof(ChainedWhereDbContext),
            context,
            workspaceAssemblyPaths,
            assemblyLoader);

        try
        {
            var (result, _) = await QueryEvaluator.EvaluateAsync(
                context,
                session,
                snippet,
                new DbLogSettings { Enabled = false },
                [typeof(ChainedWhereDbContext).Assembly, typeof(DbContext).Assembly]);

            return result;
        }
        finally
        {
            try
            {
                File.Delete(dbPath);
            }
            catch (IOException)
            {
            }
        }
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;

        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}

public sealed class ChainedWhereDbContext(DbContextOptions<ChainedWhereDbContext> options)
    : DbContext(options)
{
    public DbSet<ChainedWhereItem> Items => Set<ChainedWhereItem>();
}

public sealed class ChainedWhereItem
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Color { get; set; } = string.Empty;

    public decimal Price { get; set; }
}
