namespace LogicMCP.Language;

/// <summary>Recursive descent parser following Language/Grammar.ebnf.</summary>
public sealed class Parser
{
    readonly List<Token> tokens;
    readonly Budget budget;
    int pos, depth;
    Token Here => tokens[pos];
    internal static readonly HashSet<string> Builtins = ["zext", "cat", "shl", "shr", "rotl", "rotr", "any", "all", "parity", "const", "clog2"];
    static readonly HashSet<string> Reserved = ["TOP", "CELL", "FOR", "IN", "USE", "WIRE", .. Builtins];

    Parser(string text, string file, Budget budget)
    {
        this.budget = budget;
        tokens = Lexer.Scan(text, file, budget);
    }

    // The compiler and the MCP reference expose exactly the same source.
    public static string StandardLibrary { get; } = LoadStandardLibrary();

    static string LoadStandardLibrary()
    {
        using var reader = new StreamReader(typeof(Parser).Assembly.GetManifestResourceStream("std.logic")!);
        return reader.ReadToEnd();
    }

    public static Design Parse(string entry, IEnumerable<string> libraries, Budget budget)
    {
        Dictionary<string, Cell> cells = [];
        void ReadCells(Parser p, bool library)
        {
            if (library && p.Here.Text != "CELL") throw p.Here.Error("Expected CELL in this library.");
            while (p.Here.Text == "CELL")
            {
                Cell c = p.ParseCell();
                p.Take("\n");
                if (!cells.TryAdd(c.Name.Text, c))
                {
                    Token old = cells[c.Name.Text].Name;
                    throw c.Name.Error($"Duplicate cell {c.Name.Text}. First declared in {old.File} at line {old.Line}.");
                }
            }
            if (library) p.Take("<end>");
        }
        ReadCells(new(StandardLibrary, "std.logic", budget), true);
        int index = 0;
        foreach (var lib in libraries) ReadCells(new(lib, $"libraries[{index++}]", budget), true);
        var parser = new Parser(entry, "entry", budget);
        ReadCells(parser, false);
        parser.Take("TOP");
        Token top = parser.Name();
        Expr[] sizes = parser.Sizes();
        parser.Take("\n");
        parser.Take("<end>");
        var design = new Design(cells, top, sizes);
        NameChecks.Validate(design, budget);
        return design;
    }

    bool Eat(string s)
    {
        if (Here.Text != s) return false;
        pos++;
        return true;
    }
    void Take(string s)
    {
        if (!Eat(s)) throw Here.Error($"Expected {(s == "\n" ? "end of line" : s)}, found '{Here.Text.Trim()}'.");
    }
    Token Name()
    {
        if (!(char.IsAsciiLetter(Here.Text[0]) || Here.Text[0] == '_') || Reserved.Contains(Here.Text))
            throw Here.Error($"Expected an identifier, found '{Here.Text.Trim()}'.");
        return tokens[pos++];
    }
    T[] ListOf<T>(Func<T> item, string end, bool empty = true)
    {
        if (empty && Eat(end)) return [];
        var result = new List<T>();
        do { result.Add(item()); } while (Eat(","));
        Take(end);
        return result.ToArray();
    }

    Expr[] Sizes() => Eat("<") ? ListOf(() => Read(true), ">", false) : [];
    Port Port()
    {
        var id = Name();
        List<Expr> indices = [];
        while (Eat("["))
        {
            if (indices.Count >= 48) throw new LimitException("expansion");
            indices.Add(Read(true));
            Take("]");
        }
        return new(id, indices.ToArray());
    }
    Cell ParseCell()
    {
        Take("CELL");
        var id = Name();
        var parameters = Eat("<") ? ListOf(Name, ">", false) : [];
        Take("(");
        var inputs = ListOf(Port, ")");
        Take("->");
        Take("(");
        return new(id, parameters, inputs, ListOf(Port, ")", false), Block());
    }
    RangeSpec Range()
    {
        Take("FOR");
        var id = Name();
        Take("IN");
        var lo = Read(true);
        Take("..");
        return new(id, lo, Read(true));
    }
    Statement[] Block()
    {
        if (++depth > 128) throw new LimitException("expansion");
        Take("{"); Take("\n");
        List<Statement> result = [];
        while (!Eat("}"))
        {
            budget.Tick();
            if (Here.Text == "FOR") result.Add(new Loop(Range(), Block()));
            else if (Eat("WIRE")) result.Add(new Wire(Port()));
            else if (Eat("USE"))
            {
                var site = Port();
                Take("=");
                var type = Name();
                var sizes = Sizes();
                Take("(");
                result.Add(new Use(site, type, sizes, ListOf(() => Read(), ")")));
            }
            else
            {
                var dest = Port();
                Take("=");
                result.Add(new Equation(dest, Read()));
            }
            Take("\n");
        }
        depth--;
        return result.ToArray();
    }

    // Stop before > when parsing an angle-bracketed size.
    static int Priority(string op, bool size) => (op, size) switch
    {
        ("*", true) => 6,
        ("+" or "-", _) => 5,
        ("==" or "!=" or "<" or "<=" or ">" or ">=", false) => 4,
        ("&", false) => 3,
        ("^", false) => 2,
        ("#", false) => 1,
        _ => 0
    };

    Expr Read(bool size = false, int min = 1)
    {
        if (++depth > 128) throw new LimitException("expansion");
        budget.Tick();
        Expr value = Atom(size);
        int chain = 0;
        bool compared = false;
        while (Priority(Here.Text, size) >= min)
        {
            if (++chain > 128) throw new LimitException("expansion");
            Token op = tokens[pos++];
            int prec = Priority(op.Text, size);
            if (prec == 4 && compared) throw op.Error("Comparisons cannot be chained.");
            compared |= prec == 4;
            value = new(Kind.Operator, op, [value, Read(size, prec + 1)]);
        }
        depth--;
        return value;
    }

    Expr Atom(bool size)
    {
        Token t = Here;
        Expr value;
        if (!size && Eat("!")) return new(Kind.Operator, t, [Read(false, 7)]);
        if (Eat("(")) { value = Read(size); Take(")"); }
        else if (char.IsAsciiDigit(t.Text[0]))
        {
            pos++;
            string s = t.Text;
            bool valid = s.StartsWith("0x") ? s.Length > 2 && s[2..].All(char.IsAsciiHexDigit)
                : s.StartsWith("0b") ? s.Length > 2 && s[2..].All(c => c is '0' or '1') : s.All(char.IsAsciiDigit);
            if (!valid) throw t.Error("Invalid number.");
            value = new(Kind.Literal, t, []);
        }
        else if (!size && Eat("["))
        {
            List<Expr> items = [Read()];
            List<RangeSpec> ranges = [];
            if (Here.Text == "FOR") while (Here.Text == "FOR") ranges.Add(Range());
            else while (Eat(",")) items.Add(Read());
            Take("]");
            value = new(Kind.Array, t, items.ToArray(), ranges.ToArray());
        }
        else if (Builtins.Contains(t.Text))
        {
            if ((t.Text == "clog2") != size) throw t.Error("Use clog2 only in a static expression, for example const(clog2(N)).");
            pos++;
            Take("(");
            List<Expr> args = [Read(t.Text is "clog2" or "const")];
            if (t.Text is "zext" or "shl" or "shr" or "rotl" or "rotr" or "cat")
            {
                Take(",");
                args.Add(Read(t.Text != "cat"));
            }
            Take(")");
            value = new(Kind.Call, t, args.ToArray());
        }
        else
        {
            Name();
            value = !size && Eat("(") ? new(Kind.Call, t, ListOf(() => Read(), ")")) : new(Kind.Name, t, []);
        }
        int selectors = 0;
        while (!size && Here.Text is "[" or ".")
        {
            if (++selectors > 128) throw new LimitException("expansion");
            if (Eat(".")) value = new(Kind.Member, Name(), [value]);
            else
            {
                var opening = tokens[pos++];
                Expr hi = Read(true);
                value = Eat(":") ? new(Kind.Slice, opening, [value, hi, Read(true)]) : new(Kind.Index, opening, [value, hi]);
                Take("]");
            }
        }
        return value;
    }
}
