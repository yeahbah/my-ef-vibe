namespace MyEfVibe.Tests;

public sealed class EfProbeExpressionSanitizerTests
{
    [Fact]
    public void RemoveTranslationNeutralOperators_collapses_whitespace_before_member_access()
    {
        const string expression = "db.Employees .Include(e => e.Department) .AsNoTracking()";

        var sanitized = EfProbeExpressionSanitizer.RemoveTranslationNeutralOperators(expression);

        Assert.Equal("db.Employees.Include(e => e.Department)", sanitized);
    }

    [Fact]
    public void RemoveTranslationNeutralOperators_preserves_double_dot_inside_string_literals()
    {
        const string expression = """db.Employees.Where(e => e.Name == "Wait..." || e.Code == "A..B")""";

        var sanitized = EfProbeExpressionSanitizer.RemoveTranslationNeutralOperators(expression);

        Assert.Equal(expression, sanitized);
    }

    [Fact]
    public void RemoveTranslationNeutralOperators_preserves_range_operators()
    {
        const string expression = "db.Employees.Where(e => ids[1..3].Contains(e.BusinessEntityId))";

        var sanitized = EfProbeExpressionSanitizer.RemoveTranslationNeutralOperators(expression);

        Assert.Equal(expression, sanitized);
    }

    [Fact]
    public void RemoveTranslationNeutralOperators_does_not_strip_operators_inside_string_literals()
    {
        const string expression = """db.Employees.Where(e => e.Name == "call .AsNoTracking() later")""";

        var sanitized = EfProbeExpressionSanitizer.RemoveTranslationNeutralOperators(expression);

        Assert.Equal(expression, sanitized);
    }

    [Fact]
    public void RemoveTranslationNeutralOperators_preserves_whitespace_before_dot_inside_strings()
    {
        const string expression = """db.Employees.Where(e => e.Name == "foo .bar")""";

        var sanitized = EfProbeExpressionSanitizer.RemoveTranslationNeutralOperators(expression);

        Assert.Equal(expression, sanitized);
    }
}
