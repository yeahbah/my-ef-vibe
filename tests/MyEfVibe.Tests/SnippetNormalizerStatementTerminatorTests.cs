namespace MyEfVibe.Tests;

public sealed class SnippetNormalizerStatementTerminatorTests
{
    [Theory]
    [InlineData("using System", "using System;")]
    [InlineData("using System;", "using System;")]
    [InlineData("var x = db.Products", "var x = db.Products;")]
    [InlineData("int answer = 42", "int answer = 42;")]
    [InlineData("Func<int, int> twice = x => x * 2", "Func<int, int> twice = x => x * 2;")]
    public void ForEvaluation_normalizes_statement_terminators(string snippet, string expected)
    {
        var normalized = SnippetNormalizer.ForEvaluation(
            snippet,
            typeof(FakeRewriterDbContext));

        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("string.Join(\",\", db.Users.Select(u => u.Name))")]
    [InlineData("string.Join(\", \", db.Users.Select(u => u.Name).ToList())")]
    [InlineData("string.Join(\",\", names.Select(n => n.ToUpper()))")]
    public void ForEvaluation_lambda_expression_keeps_result_unterminated(string snippet)
    {
        var normalized = SnippetNormalizer.ForEvaluation(
            snippet,
            typeof(FakeRewriterDbContext));

        Assert.False(normalized.TrimEnd().EndsWith(';'));
        Assert.Contains("=>", normalized, StringComparison.Ordinal);
    }

    [Fact]
    public void ForEvaluation_anonymous_object_keeps_result_unterminated()
    {
        var normalized = SnippetNormalizer.ForEvaluation(
            "new { Name = \"Ann\", Id = 1 }",
            typeof(FakeRewriterDbContext));

        Assert.False(normalized.TrimEnd().EndsWith(';'));
        Assert.Contains("Name = \"Ann\"", normalized, StringComparison.Ordinal);
    }
}
