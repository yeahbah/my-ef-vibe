using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Scripting.Hosting;
using Microsoft.EntityFrameworkCore;
using MyEfVibe.Linq;

namespace MyEfVibe.Tests;

public sealed class RepositorySnippetMemberAccessEvalTests
{
    [Fact]
    public void ForEvaluation_async_filter_preserves_session_entity_member()
    {
        var normalized = SnippetNormalizer.ForEvaluation(
            "await db.Users.Where(u => u.Id == user.Id).ToListAsync();",
            typeof(ProbeHistoryDbContext));

        Assert.Contains("user.Id", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("u.Id == 0", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_include_filter_preserves_session_entity_member()
    {
        var normalized = SnippetNormalizer.ForEvaluation(
            "db.Users.Include(u => u.Id).Where(u => u.Id == user.Id).ToList();",
            typeof(ProbeHistoryDbContext));

        Assert.Contains("user.Id", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("u.Id == 0", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void TryCreateProbeExpression_still_stubs_outer_note_member()
    {
        const string statement = """
                                 await db.Users
                                     .AsNoTracking()
                                     .FirstOrDefaultAsync(u => u.Id == note.UserId)
                                 """;

        var probe = LinqDeepExpressionAdapter.TryCreateProbeExpression(
            statement,
            "User",
            typeof(FakeGuidNoteDbContext),
            typeof(FakeGuidUser).FullName);

        Assert.NotNull(probe);
        Assert.DoesNotContain("note.UserId", probe, StringComparison.Ordinal);
        Assert.Contains("Guid.Empty", probe, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EvaluateAsync_async_filter_uses_session_entity_member()
    {
        await using var context = CreateContext();
        context.Users.AddRange(
            new ProbeHistoryUser { Id = 1 },
            new ProbeHistoryUser { Id = 2 });
        await context.SaveChangesAsync();

        using var assemblyLoader = CreateAssemblyLoader();
        var session = new ScriptSession(
            typeof(ProbeHistoryDbContext),
            context,
            CreateWorkspaceAssemblyPaths(),
            assemblyLoader);

        await session.EvaluateAsync("var user = new ProbeHistoryUser { Id = 2 };");

        var result = await session.EvaluateAsync(
            "await db.Users.Where(u => u.Id == user.Id).ToListAsync();");

        var users = Assert.IsAssignableFrom<IEnumerable<ProbeHistoryUser>>(result);
        Assert.Equal([2], users.Select(static row => row.Id).ToArray());
    }

    [Fact]
    public async Task EvaluateAsync_sync_filter_uses_session_entity_member()
    {
        await using var context = CreateContext();
        context.Users.AddRange(
            new ProbeHistoryUser { Id = 1 },
            new ProbeHistoryUser { Id = 2 });
        await context.SaveChangesAsync();

        using var assemblyLoader = CreateAssemblyLoader();
        var session = new ScriptSession(
            typeof(ProbeHistoryDbContext),
            context,
            CreateWorkspaceAssemblyPaths(),
            assemblyLoader);

        await session.EvaluateAsync("var user = new ProbeHistoryUser { Id = 2 };");

        var result = await session.EvaluateAsync(
            "db.Users.Where(u => u.Id == user.Id).ToList();");

        var users = Assert.IsAssignableFrom<IEnumerable<ProbeHistoryUser>>(result);
        Assert.Equal([2], users.Select(static row => row.Id).ToArray());
    }

    private static ProbeHistoryDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ProbeHistoryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ProbeHistoryDbContext(options);
    }

    private static InteractiveAssemblyLoader CreateAssemblyLoader()
    {
        var assemblyLoader = new InteractiveAssemblyLoader();
        assemblyLoader.RegisterDependency(typeof(ProbeHistoryDbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(DbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(ReplQueryableRuntime).Assembly);

        return assemblyLoader;
    }

    private static ImmutableHashSet<string> CreateWorkspaceAssemblyPaths()
    {
        return new[]
            {
                typeof(ProbeHistoryDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
