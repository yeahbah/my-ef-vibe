using System.Collections;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Scripting.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MyEfVibe.Tests;

public sealed class SelectManyJoinEvalRewriteTests
{
    [Fact]
    public void ForEvaluation_selectmany_where_does_not_bind_root_entity()
    {
        const string snippet = "db.Users.SelectMany(u => u.Notes).Where(n => n.Id > 0).ToList()";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(SelectManyUserDbContext));

        Assert.DoesNotContain("Where<global::MyEfVibe.Tests.SelectManyUser>", normalized, StringComparison.Ordinal);
        Assert.Contains("SelectMany", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_selectmany_select_does_not_cast_back_to_entity()
    {
        const string snippet = "db.Users.SelectMany(u => u.Notes).Select(n => n.Text).ToList()";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(SelectManyUserDbContext));

        Assert.DoesNotContain("IQueryable<global::MyEfVibe.Tests.SelectManyUser>", normalized, StringComparison.Ordinal);
        Assert.Contains("n.Text", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_join_where_does_not_bind_root_entity()
    {
        const string snippet =
            "db.Users.Join(db.Notes, u => u.Id, n => n.UserId, (u, n) => n).Where(n => n.Id > 0).ToList()";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(SelectManyUserDbContext));

        Assert.DoesNotContain("Where<global::MyEfVibe.Tests.SelectManyUser>", normalized, StringComparison.Ordinal);
        Assert.Contains(".Join(", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public async Task EvaluateAsync_selectmany_where_returns_flattened_rows()
    {
        await using var context = CreateContext();
        var session = CreateSession(context);

        var result = await session.EvaluateAsync(
            "db.Users.SelectMany(u => u.Notes).Where(n => n.Id > 0).ToList()");

        var notes = Assert.IsAssignableFrom<IEnumerable>(result).Cast<SelectManyNote>().ToArray();
        Assert.Single(notes);
        Assert.Equal(10, notes[0].Id);
        Assert.Equal("n1", notes[0].Text);
    }

    [Fact]
    public async Task EvaluateAsync_selectmany_select_returns_projected_values()
    {
        await using var context = CreateContext();
        var session = CreateSession(context);

        var result = await session.EvaluateAsync(
            "db.Users.SelectMany(u => u.Notes).Select(n => n.Text).ToList()");

        var values = Assert.IsAssignableFrom<IEnumerable>(result).Cast<string>().ToArray();
        Assert.Equal(["n1"], values);
    }

    [Fact]
    public async Task EvaluateAsync_join_where_returns_matching_rows()
    {
        await using var context = CreateContext();
        var session = CreateSession(context);

        var result = await session.EvaluateAsync(
            "db.Users.Join(db.Notes, u => u.Id, n => n.UserId, (u, n) => n).Where(n => n.Id > 0).ToList()");

        var notes = Assert.IsAssignableFrom<IEnumerable>(result).Cast<SelectManyNote>().ToArray();
        Assert.Single(notes);
        Assert.Equal("n1", notes[0].Text);
    }

    [Fact]
    public async Task EvaluateAsync_where_then_selectmany_still_returns_notes()
    {
        await using var context = CreateContext();
        var session = CreateSession(context);

        var result = await session.EvaluateAsync(
            "db.Users.Where(u => u.Id > 0).SelectMany(u => u.Notes).ToList()");

        var notes = Assert.IsAssignableFrom<IEnumerable>(result).Cast<SelectManyNote>().ToArray();
        Assert.Single(notes);
        Assert.Equal(10, notes[0].Id);
    }

    [Fact]
    public async Task EvaluateAsync_selectmany_first_predicate_returns_note()
    {
        await using var context = CreateContext();
        var session = CreateSession(context);

        var result = await session.EvaluateAsync(
            "db.Users.SelectMany(u => u.Notes).First(n => n.Text == \"n1\")");

        var note = Assert.IsType<SelectManyNote>(result);
        Assert.Equal(10, note.Id);
    }

    private static SelectManyUserDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<SelectManyUserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new SelectManyUserDbContext(options);
        var user = new SelectManyUser { Id = 1, Name = "Ada" };
        var note = new SelectManyNote { Id = 10, UserId = 1, Text = "n1" };
        user.Notes.Add(note);
        context.Users.Add(user);
        context.Notes.Add(note);
        context.SaveChanges();
        return context;
    }

    private static ScriptSession CreateSession(SelectManyUserDbContext context)
    {
        var assemblyLoader = new InteractiveAssemblyLoader();
        assemblyLoader.RegisterDependency(typeof(SelectManyUserDbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(DbContext).Assembly);
        assemblyLoader.RegisterDependency(typeof(ReplQueryableRuntime).Assembly);

        var workspaceAssemblyPaths = new[]
            {
                typeof(SelectManyUserDbContext).Assembly.Location,
                typeof(DbContext).Assembly.Location,
                typeof(ReplQueryableRuntime).Assembly.Location
            }
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);

        return new ScriptSession(
            typeof(SelectManyUserDbContext),
            context,
            workspaceAssemblyPaths,
            assemblyLoader);
    }
}

public sealed class SelectManyUserDbContext(DbContextOptions<SelectManyUserDbContext> options) : DbContext(options)
{
    public DbSet<SelectManyUser> Users => Set<SelectManyUser>();

    public DbSet<SelectManyNote> Notes => Set<SelectManyNote>();
}

public sealed class SelectManyUser
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public List<SelectManyNote> Notes { get; set; } = [];
}

public sealed class SelectManyNote
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public string Text { get; set; } = string.Empty;
}
