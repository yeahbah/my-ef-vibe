namespace MyEfVibe.Tests;

public sealed class SnippetNormalizerDoubleDotTests
{
    [Fact]
    public void ForEvaluation_preserves_ellipsis_inside_string_filter()
    {
        const string snippet = """db.Employees.Where(e => "Wait..." == "Wait...").ToList()""";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(FakeAdventureWorksDbContext));

        Assert.Contains("\"Wait...\"", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_preserves_double_dot_inside_string_filter()
    {
        const string snippet = """db.Employees.Where(e => "A..B" == "A..B").ToList()""";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(FakeAdventureWorksDbContext));

        Assert.Contains("\"A..B\"", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("\"A.B\"", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_preserves_range_operator_in_take_argument()
    {
        const string snippet = "db.Employees.Where(e => e.BusinessEntityId > 0).Take(ids[1..3].Length).ToList()";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(FakeAdventureWorksDbContext));

        Assert.Contains("ids[1..3]", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("ids[1.3]", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_query_comprehension_preserves_double_dot_in_string()
    {
        const string snippet = """
                               from employee in db.Employees
                               where "A..B" == "A..B"
                               select employee
                               """;

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(FakeAdventureWorksDbContext));

        Assert.Contains("\"A..B\"", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("\"A.B\"", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }

    [Fact]
    public void ForEvaluation_async_query_preserves_ellipsis_inside_string_filter()
    {
        const string snippet = """await db.Employees.Where(e => "Wait..." == "Wait...").ToListAsync()""";

        var normalized = SnippetNormalizer.ForEvaluation(snippet, typeof(FakeAdventureWorksDbContext));

        Assert.Contains("\"Wait...\"", normalized, StringComparison.Ordinal);
        ProbeTestHelper.AssertParsesAsScript(normalized);
    }
}
