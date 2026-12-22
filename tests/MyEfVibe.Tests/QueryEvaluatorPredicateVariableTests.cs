using System.Collections.Immutable;
using System.Linq.Expressions;
using Microsoft.CodeAnalysis.Scripting.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MyEfVibe.Tests;

public sealed class QueryEvaluatorPredicateVariableTests
{
    [Fact]
    public async Task EvaluateAsync_First_with_predicate_variable_returns_matching_row()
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

        await session.EvaluateAsync(
            "var pred = (Expression<Func<ProbeHistoryUser, bool>>)(user => user.Id == 2);");

        var (result, _) = await QueryEvaluator.EvaluateAsync(
            context,
            session,
            "db.Users.First(pred)",
            new DbLogSettings { Enabled = true },
            [typeof(ProbeHistoryDbContext).Assembly, typeof(ReplQueryableRuntime).Assembly]);

        var user = Assert.IsType<ProbeHistoryUser>(result);
        Assert.Equal(2, user.Id);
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
        assemblyLoader.RegisterDependency(typeof(Expression).Assembly);

        return assemblyLoader;
    }

    private static ImmutableHashSet<string> CreateWorkspaceAssemblyPaths()
    {
        return new[]
            {
                typeof(ProbeHistoryDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location,
                typeof(Expression).Assembly.Location
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
