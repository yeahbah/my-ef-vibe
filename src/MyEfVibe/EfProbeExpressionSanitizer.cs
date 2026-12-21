using System.Text;
using System.Text.RegularExpressions;

namespace MyEfVibe;

/// <summary>
///     Removes EF operators that do not affect translated SQL from deep-scan probe expressions.
/// </summary>
internal static class EfProbeExpressionSanitizer
{
    private static readonly string[] TranslationNeutralOperators =
    [
        "AsNoTracking",
        "AsTracking",
        "AsNoTrackingWithIdentityResolution",
        "AsSplitQuery",
        "AsSingleQuery",
        "IgnoreQueryFilters",
        "IgnoreAutoIncludes"
    ];

    internal static string RemoveTranslationNeutralOperators(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return expression;
        }

        var stripped = TransformCodeSpans(expression, StripOperatorsFromCode);
        var collapsed = TransformCodeSpans(stripped, CollapseWhitespaceBeforeMemberAccess);

        // Do not collapse ".." globally. That rewrite mutates string literals ("Wait..." -> "Wait.")
        // and C# range operators (ids[1..3] -> ids[1.3]) on live eval paths that call this sanitizer.
        return collapsed.Trim();
    }

    private static string StripOperatorsFromCode(string code)
    {
        var result = code;

        foreach (var operatorName in TranslationNeutralOperators)
        {
            var pattern = $@"\.(?:\s*)?{Regex.Escape(operatorName)}\s*\(\s*\)";

            result = Regex.Replace(result, pattern, string.Empty, RegexOptions.CultureInvariant);
        }

        return result;
    }

    private static string CollapseWhitespaceBeforeMemberAccess(string code)
    {
        return Regex.Replace(code, @"\s+\.", ".", RegexOptions.CultureInvariant);
    }

    private static string TransformCodeSpans(string expression, Func<string, string> transformCode)
    {
        var builder = new StringBuilder(expression.Length);
        var codeStart = 0;
        var index = 0;

        while (index < expression.Length)
        {
            if (TrySkipNonCode(expression, index, out var endExclusive))
            {
                if (index > codeStart)
                {
                    builder.Append(transformCode(expression[codeStart..index]));
                }

                builder.Append(expression[index..endExclusive]);
                index = endExclusive;
                codeStart = index;
                continue;
            }

            index++;
        }

        if (codeStart < expression.Length)
        {
            builder.Append(transformCode(expression[codeStart..]));
        }

        return builder.ToString();
    }

    private static bool TrySkipNonCode(string text, int index, out int endExclusive)
    {
        endExclusive = index;

        if (index + 1 < text.Length && text[index] == '/' && text[index + 1] == '/')
        {
            var newline = text.IndexOf('\n', index + 2);
            endExclusive = newline < 0 ? text.Length : newline;
            return true;
        }

        if (index + 1 < text.Length && text[index] == '/' && text[index + 1] == '*')
        {
            var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
            endExclusive = close < 0 ? text.Length : close + 2;
            return true;
        }

        if (TrySkipCharLiteral(text, index, out endExclusive)
            || TrySkipStringLiteral(text, index, out endExclusive))
        {
            return true;
        }

        return false;
    }

    private static bool TrySkipCharLiteral(string text, int index, out int endExclusive)
    {
        endExclusive = index;

        if (text[index] != '\'')
        {
            return false;
        }

        var cursor = index + 1;

        while (cursor < text.Length)
        {
            if (text[cursor] == '\\')
            {
                cursor += 2;
                continue;
            }

            if (text[cursor] == '\'')
            {
                endExclusive = cursor + 1;
                return true;
            }

            cursor++;
        }

        endExclusive = text.Length;
        return true;
    }

    private static bool TrySkipStringLiteral(string text, int index, out int endExclusive)
    {
        endExclusive = index;

        if (!TryGetStringLiteralStart(text, index, out var quoteIndex, out var isVerbatim, out var isRaw, out var isInterpolated))
        {
            return false;
        }

        if (isRaw)
        {
            endExclusive = SkipRawStringLiteral(text, quoteIndex);
            return true;
        }

        endExclusive = isVerbatim
            ? SkipVerbatimStringLiteral(text, quoteIndex, isInterpolated)
            : SkipRegularStringLiteral(text, quoteIndex, isInterpolated);
        return true;
    }

    private static bool TryGetStringLiteralStart(
        string text,
        int index,
        out int quoteIndex,
        out bool isVerbatim,
        out bool isRaw,
        out bool isInterpolated)
    {
        quoteIndex = index;
        isVerbatim = false;
        isRaw = false;
        isInterpolated = false;

        var cursor = index;

        if (cursor < text.Length && text[cursor] == '$')
        {
            isInterpolated = true;
            cursor++;

            if (cursor < text.Length && text[cursor] == '@')
            {
                isVerbatim = true;
                cursor++;
            }
        }
        else if (cursor < text.Length && text[cursor] == '@')
        {
            isVerbatim = true;
            cursor++;

            if (cursor < text.Length && text[cursor] == '$')
            {
                isInterpolated = true;
                cursor++;
            }
        }

        if (cursor >= text.Length || text[cursor] != '"')
        {
            return false;
        }

        quoteIndex = cursor;
        isRaw = !isVerbatim && cursor + 2 < text.Length && text[cursor + 1] == '"' && text[cursor + 2] == '"';
        return true;
    }

    private static int SkipRegularStringLiteral(string text, int quoteIndex, bool isInterpolated)
    {
        var cursor = quoteIndex + 1;

        while (cursor < text.Length)
        {
            if (text[cursor] == '\\')
            {
                cursor += 2;
                continue;
            }

            if (isInterpolated && text[cursor] == '{')
            {
                if (cursor + 1 < text.Length && text[cursor + 1] == '{')
                {
                    cursor += 2;
                    continue;
                }

                cursor = SkipInterpolationHole(text, cursor);
                continue;
            }

            if (text[cursor] == '"')
            {
                return cursor + 1;
            }

            cursor++;
        }

        return text.Length;
    }

    private static int SkipVerbatimStringLiteral(string text, int quoteIndex, bool isInterpolated)
    {
        var cursor = quoteIndex + 1;

        while (cursor < text.Length)
        {
            if (text[cursor] == '"')
            {
                if (cursor + 1 < text.Length && text[cursor + 1] == '"')
                {
                    cursor += 2;
                    continue;
                }

                return cursor + 1;
            }

            if (isInterpolated && text[cursor] == '{')
            {
                if (cursor + 1 < text.Length && text[cursor + 1] == '{')
                {
                    cursor += 2;
                    continue;
                }

                cursor = SkipInterpolationHole(text, cursor);
                continue;
            }

            cursor++;
        }

        return text.Length;
    }

    private static int SkipRawStringLiteral(string text, int quoteIndex)
    {
        var delimiterLength = 0;

        while (quoteIndex + delimiterLength < text.Length && text[quoteIndex + delimiterLength] == '"')
        {
            delimiterLength++;
        }

        var cursor = quoteIndex + delimiterLength;

        while (cursor < text.Length)
        {
            if (text[cursor] != '"')
            {
                cursor++;
                continue;
            }

            var run = 0;

            while (cursor + run < text.Length && text[cursor + run] == '"')
            {
                run++;
            }

            if (run >= delimiterLength)
            {
                return cursor + delimiterLength;
            }

            cursor += run;
        }

        return text.Length;
    }

    private static int SkipInterpolationHole(string text, int openBraceIndex)
    {
        var depth = 0;
        var cursor = openBraceIndex;

        while (cursor < text.Length)
        {
            if (TrySkipNonCode(text, cursor, out var skippedEnd) && skippedEnd > cursor)
            {
                cursor = skippedEnd;
                continue;
            }

            if (text[cursor] == '{')
            {
                depth++;
                cursor++;
                continue;
            }

            if (text[cursor] == '}')
            {
                depth--;
                cursor++;

                if (depth == 0)
                {
                    return cursor;
                }

                continue;
            }

            cursor++;
        }

        return text.Length;
    }
}
