using System.Collections;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Scripting.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MyEfVibe.Tests;

public sealed class SnippetNormalizerMultiStatementTerminatorTests
{
    [Fact]
    public void ForEvaluation_one_line_assignment_keeps_trailing_count_expression()
    {
        const string snippet = "var names = db.Users.Select(user => user.Name).ToList(); names.Count()";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(FakeRewriterDbContext));

        Assert.StartsWith("var names =", normalized, StringComparison.Ordinal);
        Assert.EndsWith("names.Count()", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("names.Count();", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_one_line_assignment_keeps_trailing_member_expression()
    {
        const string snippet = "var user = db.Users.First(); user.Name";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(FakeRewriterDbContext));

        Assert.EndsWith("user.Name", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("user.Name;", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_does_not_split_on_semicolon_inside_string_literal()
    {
        const string snippet = "var label = \"a;b\"; label";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(FakeRewriterDbContext));

        Assert.Equal("var label = \"a;b\"; label", normalized);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_single_var_assignment_still_keeps_terminator()
    {
        var normalized = SnippetNormalizer.ForEvaluation("var x = db.Users", typeof(FakeRewriterDbContext));

        Assert.Equal("var x = db.Users;", normalized);
    }

    [Fact]
    public async Task EvaluateAsync_one_line_assignment_then_count_returns_row_count()
    {
        await using var context = CreateContext();
        using var assemblyLoader = CreateAssemblyLoader();
        var session = CreateSession(context, assemblyLoader);

        var result = await session.EvaluateAsync(
            "var names = db.Users.Select(user => user.Name).ToList(); names.Count()");

        Assert.Equal(2, result);
    }

    [Fact]
    public async Task EvaluateAsync_one_line_assignment_then_member_returns_value()
    {
        await using var context = CreateContext();
        using var assemblyLoader = CreateAssemblyLoader();
        var session = CreateSession(context, assemblyLoader);

        var result = await session.EvaluateAsync("var user = db.Users.OrderBy(u => u.Id).First(); user.Name");

        Assert.Equal("Ada", result);
    }

    [Fact]
    public async Task EvaluateAsync_multiline_assignment_then_count_still_returns_row_count()
    {
        await using var context = CreateContext();
        using var assemblyLoader = CreateAssemblyLoader();
        var session = CreateSession(context, assemblyLoader);

        var result = await session.EvaluateAsync(
            """
            var names = db.Users.Select(user => user.Name).ToList();
            names.Count()
            """);

        Assert.Equal(2, result);
    }

    [Fact]
    public async Task EvaluateAsync_filtered_one_line_assignment_then_count_returns_matching_count()
    {
        await using var context = CreateContext();
        using var assemblyLoader = CreateAssemblyLoader();
        var session = CreateSession(context, assemblyLoader);

        var result = await session.EvaluateAsync(
            "var rows = db.Users.Where(user => user.Name == \"Ada\").ToList(); rows.Count()");

        Assert.Equal(1, Assert.IsType<int>(result));
    }

    private static FakeRewriterDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<FakeRewriterDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new FakeRewriterDbContext(options);
        context.Users.AddRange(
            new FakeRewriterUser { Id = 1, Name = "Ada" },
            new FakeRewriterUser { Id = 2, Name = "Grace" });
        context.SaveChanges();
        return context;
    }

    private static InteractiveAssemblyLoader CreateAssemblyLoader()
    {
        var assemblyLoader = new InteractiveAssemblyLoader();
        assemblyLoader.RegisterDependency(typeof(FakeRewriterDbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(DbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(ReplQueryableRuntime).Assembly);
        return assemblyLoader;
    }

    private static ScriptSession CreateSession(
        FakeRewriterDbContext context,
        InteractiveAssemblyLoader assemblyLoader)
    {
        var workspaceAssemblyPaths = new[]
            {
                typeof(FakeRewriterDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);

        return new ScriptSession(
            typeof(FakeRewriterDbContext),
            context,
            workspaceAssemblyPaths,
            assemblyLoader);
    }
}
