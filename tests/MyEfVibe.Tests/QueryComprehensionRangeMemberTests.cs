using System.Collections;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Scripting.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MyEfVibe.Tests;

public sealed class QueryComprehensionRangeMemberTests
{
    [Fact]
    public void ForEvaluation_query_comprehension_preserves_range_member()
    {
        const string snippet = """
                               from product in db.Products
                               where product.Name == "Bike"
                               select product.Name
                               """;

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(QueryCompProductDbContext));

        Assert.Contains("product.Name", normalized, StringComparison.Ordinal);
        Assert.Contains("\"Bike\"", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("\"\"", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public async Task EvaluateAsync_query_comprehension_select_name_returns_product_names()
    {
        await using var harness = await CreateHarnessAsync();

        var result = await harness.Session.EvaluateAsync(
            "(from product in db.Products select product.Name).ToList()");

        var names = Assert.IsAssignableFrom<IEnumerable>(result)
            .Cast<object?>()
            .Select(static value => Assert.IsType<string>(value))
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(["Bike", "Chain"], names);
    }

    [Fact]
    public async Task EvaluateAsync_query_comprehension_where_name_returns_matching_product()
    {
        await using var harness = await CreateHarnessAsync();

        var result = await harness.Session.EvaluateAsync(
            "(from product in db.Products where product.Name == \"Bike\" select product).ToList()");

        var products = Assert.IsAssignableFrom<IEnumerable>(result)
            .Cast<object?>()
            .Select(static value => Assert.IsType<QueryCompProduct>(value))
            .ToArray();

        Assert.Single(products);
        Assert.Equal("Bike", products[0].Name);
        Assert.Equal(2, products[0].ProductId);
    }

    [Fact]
    public async Task EvaluateAsync_query_comprehension_join_select_name_returns_product_names()
    {
        await using var harness = await CreateHarnessAsync();

        var result = await harness.Session.EvaluateAsync(
            "(from product in db.Products join other in db.Products on product.ProductId equals other.ProductId select other.Name).ToList()");

        var names = Assert.IsAssignableFrom<IEnumerable>(result)
            .Cast<object?>()
            .Select(static value => Assert.IsType<string>(value))
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(["Bike", "Chain"], names);
    }

    private static async Task<QueryCompHarness> CreateHarnessAsync()
    {
        var options = new DbContextOptionsBuilder<QueryCompProductDbContext>()
            .UseSqlite($"Data Source=query-range-{Guid.NewGuid():N};Mode=Memory;Cache=Shared")
            .Options;

        var context = new QueryCompProductDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();
        context.Products.AddRange(
            new QueryCompProduct { ProductId = 1, Name = "Chain", ListPrice = 10 },
            new QueryCompProduct { ProductId = 2, Name = "Bike", ListPrice = 20 });
        await context.SaveChangesAsync();

        var assemblyLoader = new InteractiveAssemblyLoader();
        assemblyLoader.RegisterDependency(typeof(QueryCompProductDbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(DbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(ReplQueryableRuntime).Assembly);

        var workspaceAssemblyPaths = new[]
            {
                typeof(QueryCompProductDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location,
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);

        var session = new ScriptSession(
            typeof(QueryCompProductDbContext),
            context,
            workspaceAssemblyPaths,
            assemblyLoader);

        return new QueryCompHarness(context, assemblyLoader, session);
    }

    private sealed class QueryCompHarness(
        QueryCompProductDbContext context,
        InteractiveAssemblyLoader assemblyLoader,
        ScriptSession session) : IAsyncDisposable
    {
        internal ScriptSession Session { get; } = session;

        public async ValueTask DisposeAsync()
        {
            assemblyLoader.Dispose();
            await context.DisposeAsync();
        }
    }
}
