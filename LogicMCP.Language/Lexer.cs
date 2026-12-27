using System.Text.RegularExpressions;
namespace LogicMCP.Language;

internal static partial class Lexer
{
    [GeneratedRegex(@"//.*|[ \t]+|[A-Za-z0-9_]+|->|\.\.|[!=<>]=|.")]
    private static partial Regex Symbols();

    public static List<Token> Scan(string text, string file, Budget budget)
    {
        var tokens = new List<Token>();
        int line = 0, nesting = 0;
        foreach (var source in text.ReplaceLineEndings("\n").Split('\n'))
        {
            line++;
            int first = tokens.Count;
            foreach (Match match in Symbols().Matches(source))
            {
                budget.Tick();
                var s = match.Value;
                if (s[0] is ' ' or '\t' || s.StartsWith("//")) continue;
                if (s is "(" or "[") nesting++;
                if (s is ")" or "]") nesting--;
                if (s.Length > 4096 || nesting > 128) throw new LimitException("expansion");
                var t = new Token(s, file, line, match.Index + 1);
                if (nesting < 0) throw t.Error("Unexpected closing bracket.");
                tokens.Add(t);
            }
            if (first != tokens.Count && nesting == 0)
                tokens.Add(new("\n", file, line, source.Length + 1));
        }
        tokens.Add(new("<end>", file, line + 1, 1));
        return tokens;
    }
}
