using System.Numerics;
using LogicMCP.Core;
using LogicMCP.Language;
namespace LogicMCP.Solvers;

/// <summary>Sparse multilinear arithmetic over Boolean inputs. Coefficients are
/// exact integers with a shared power-of-two denominator. A term is a product of A, !A and xA = 2*A - 1 factors.
/// The three bit sets are disjoint and have no machine-word width limit.</summary>
internal sealed class Algebra(Budget budget)
{
    readonly record struct Term(BigInteger A, BigInteger Not, BigInteger X)
    {
        public Term Without(BigInteger bit) => new(A & ~bit, Not & ~bit, X & ~bit);
        public int Factor(BigInteger bit, bool high)
        {
            if ((X & bit) != 0) return high ? 1 : -1;
            return ((high ? Not : A) & bit) != 0 ? 0 : 1;
        }
        public BigInteger Sum(int dimensions)
        {
            // A signed factor sums to zero. Each ordinary literal fixes one bit.
            if (X != 0) return 0;
            return BigInteger.One << (dimensions - (int)BigInteger.PopCount(A | Not));
        }
    }
    sealed class Polynomial : Dictionary<Term, BigInteger> { }
    sealed class TooLarge : Exception { }
    readonly long startBytes = GC.GetAllocatedBytesForCurrentThread();
    // Allow a product of 15 independent signed pairs (Pal30) to finish.
    // Keep the independent 16 MiB allocation cutoff for Auto fallback.
    const int WorkLimit = 300_000, TermLimit = 32_768;
    int work;

    void Charge()
    {
        if ((++work & 255) != 0) return;
        budget.Check();
        if (work >= WorkLimit || GC.GetAllocatedBytesForCurrentThread() - startBytes > 16 * 1024 * 1024)
            throw new TooLarge();
    }

    // Merge two terms sharing the same remainder R by testing the two
    // coefficients of R at A=0 and A=1. This includes A-!A=xA and xA+1=2A.
    void Add(Polynomial result, Term term, BigInteger coefficient)
    {
        Charge();
        while (coefficient != 0)
        {
            if (result.Remove(term, out var other))
            {
                coefficient += other;
                continue;
            }
            // Matching all possible one-factor neighbours is quadratic.
            // Above this threshold combine equal keys only. This changes
            // compression, never the polynomial's value.
            if (result.Count >= TermLimit) throw new TooLarge();
            if (result.Count >= 16)
            {
                result.Add(term, coefficient);
                return;
            }
            bool merged = false;
            foreach (var (u, c) in result)
            {
                Charge();
                var bit = (u.A ^ term.A) | (u.Not ^ term.Not) | (u.X ^ term.X);
                if (!BigInteger.IsPow2(bit)) continue;
                BigInteger low = coefficient * term.Factor(bit, false) + c * u.Factor(bit, false);
                BigInteger high = coefficient * term.Factor(bit, true) + c * u.Factor(bit, true);
                if (low != 0 && high != 0 && low != high && low != -high) continue;
                result.Remove(u);
                var r = u.Without(bit);
                term = low == high ? r : low == 0 ? r with { A = r.A | bit } :
                     high == 0 ? r with { Not = r.Not | bit } : r with { X = r.X | bit };
                coefficient = high == 0 ? low : high;
                merged = true;
                break;
            }
            if (merged) continue;
            result.Add(term, coefficient);
            return;
        }
    }

    // P / 2^Shift represents a gate. Keep the denominator explicit so
    // parity can be stored as (1 +/- product of signed factors) / 2.
    readonly record struct Value(Polynomial P, int Shift = 0);

    Value Normalize(Polynomial p, int shift)
    {
        if (p.Count == 0) return new(p);
        if (shift == 0) return new(p);
        int common = shift;
        foreach (var c in p.Values)
        {
            Charge();
            if (!c.IsEven) return new(p, shift);
            common = Math.Min(common, (int)BigInteger.TrailingZeroCount(c));
        }
        foreach (var key in p.Keys) { Charge(); p[key] >>= common; }
        return new(p, shift - common);
    }

    // 1 - x, or 1 - 2x for the sign used in XOR.
    Value Complement(Value x, bool twice = false)
    {
        var p = new Polynomial { [default] = BigInteger.One << x.Shift };
        foreach (var (term, c) in x.P) Add(p, term, twice ? -(c << 1) : -c);
        return Normalize(p, x.Shift);
    }

    Value Product(Value a, Value b)
    {
        int shift = a.Shift + b.Shift;
        if (shift > 4096) throw new TooLarge();
        return Normalize(Multiply(a.P, b.P), shift);
    }

    // For an input or a parity prefix, extract 1-2x as a signed monomial
    // directly, avoiding three temporary polynomials per gate.
    static bool TrySign(Value x, out BigInteger mask, out int sign)
    {
        mask = sign = 0;
        if (x.Shift == 0 && x.P.Count == 1)
        {
            var (term, c) = x.P.First();
            if (c != 1 || !term.X.IsZero) return false;
            mask = term.A | term.Not;
            sign = term.Not.IsZero ? -1 : 1;
            return BigInteger.IsPow2(mask);
        }
        if (x.Shift != 1 || x.P.Count != 2 || x.P.GetValueOrDefault(default) != 1) return false;
        foreach (var (term, c) in x.P)
        {
            if (term.X.IsZero || !term.A.IsZero || !term.Not.IsZero || BigInteger.Abs(c) != 1) continue;
            mask = term.X;
            sign = -c.Sign;
            return true;
        }
        return false;
    }

    Value Xor(Value a, Value b)
    {
        // 1-2(a XOR b) = (1-2a)(1-2b). Repeated signed factors cancel.
        if (TrySign(a, out var left, out int s) && TrySign(b, out var right, out int t))
        {
            var mask = left ^ right;
            if (mask.IsZero) return s == t ? new(new()) : new(new() { [default] = 1 });
            return new(new() { [default] = 1, [new(0, 0, mask)] = -s * t }, 1);
        }
        var twice = Complement(Product(Complement(a, true), Complement(b, true)));
        return Normalize(twice.P, twice.Shift + 1);
    }

    Polynomial Multiply(Polynomial a, Polynomial b)
    {
        Polynomial result = new();
        foreach (var (p, cp) in a)
            foreach (var (q, cq) in b)
            {
                Charge();
                // A*!A vanishes. xA*xA = 1, A*xA = A and !A*xA = -!A.
                if (((p.A & q.Not) | (p.Not & q.A)) != 0) continue;
                var positive = p.A | q.A;
                var negative = p.Not | q.Not;
                var signed = (p.X ^ q.X) & ~(positive | negative);
                bool flip = !BigInteger.PopCount((p.Not & q.X) | (q.Not & p.X)).IsEven;
                Add(result, new(positive, negative, signed), flip ? -cp * cq : cp * cq);
            }
        return result;
    }

    Value Build(Evaluation plan)
    {
        var gates = plan.Gates;
        var needed = plan.TargetCone();
        var polys = new Value[gates.Length];
        polys[0] = new(new());
        polys[1] = new(new() { [default] = 1 });
        for (int i = 2; i < gates.Length; i++)
        {
            if (!needed[i]) continue;
            Charge();
            var g = gates[i];
            if (g.Op == Op.Input)
            {
                polys[i] = new(new() { [new(BigInteger.One << g.A, 0, 0)] = 1 });
                continue;
            }
            var a = polys[g.A];
            var b = polys[g.B];
            polys[i] = g.Op switch
            {
                Op.Not => Complement(a),
                Op.And => Product(a, b),
                Op.Or => Complement(Product(Complement(a), Complement(b))),
                Op.Xor => Xor(a, b),
                _ => throw new InvalidOperationException()
            };
        }
        return polys[plan.Target];
    }

    BigInteger Sum(Polynomial p, int dimensions)
    {
        BigInteger sum = 0;
        foreach (var (term, c) in p)
        {
            Charge();
            sum += c * term.Sum(dimensions);
        }
        return sum;
    }

    // At each bit, count the assignments in the low half. Descend into
    // the high half only when the low half is empty.
    BigInteger Witness(Polynomial p, int dimensions)
    {
        BigInteger result = 0;
        for (int i = dimensions - 1; i >= 0; i--)
        {
            if (p.Count == 1 && p.ContainsKey(default)) break;
            var bit = BigInteger.One << i;
            Polynomial Branch(bool high)
            {
                Polynomial child = new();
                foreach (var (t, c) in p) Add(child, t.Without(bit), c * t.Factor(bit, high));
                return child;
            }
            var low = Branch(false);
            if (Sum(low, i) > 0) p = low;
            else { p = Branch(true); result |= bit; }
        }
        return result;
    }

    // Recognize a product of literals (or its complement) without constructing
    // all prefix polynomials. For example all(x) on a 10,000-bit port needs
    // a single term, but storing 10,000 expanding prefixes wastes memory.
    static bool LiteralProduct(Evaluation plan, Budget budget, out BigInteger count, out BigInteger first)
    {
        count = first = 0;
        int id = plan.Target;
        bool invert = false;
        while (plan.Gates[id].Op == Op.Not) { invert = !invert; id = plan.Gates[id].A; }
        var root = plan.Gates[id].Op;
        if (root is not (Op.And or Op.Or or Op.Input)) return false;
        bool conjunction = root != Op.Or;
        invert ^= !conjunction;
        Stack<(int Id, bool High)> stack = new();
        HashSet<(int, bool)> seen = [];
        byte[] mask = new byte[(plan.FreeBits + 7) / 8];
        int fixedBits = 0, lowest = int.MaxValue;
        bool conflict = false;
        stack.Push((id, conjunction));
        while (stack.TryPop(out var pair))
        {
            budget.Tick();
            if (!seen.Add(pair)) continue;
            var gate = plan.Gates[pair.Id];
            if (gate.Op == Op.Not) stack.Push((gate.A, !pair.High));
            else if (gate.Op == Op.Input)
            {
                if (seen.Contains((pair.Id, !pair.High))) conflict = true;
                if (pair.High) mask[gate.A / 8] |= (byte)(1 << (gate.A % 8));
                lowest = Math.Min(lowest, gate.A);
                fixedBits++;
            }
            else if (gate.Op == (pair.High ? Op.And : Op.Or))
            {
                stack.Push((gate.A, pair.High));
                stack.Push((gate.B, pair.High));
            }
            else return false;
        }
        if (conflict) { count = invert ? plan.End : 0; return true; }
        count = BigInteger.One << (plan.FreeBits - fixedBits);
        first = new BigInteger(mask, isUnsigned: true);
        if (invert)
        {
            count = plan.End - count;
            first = first == 0 ? BigInteger.One << lowest : 0;
        }
        return true;
    }

    internal static bool TrySolve(Evaluation plan, bool witness, Budget budget, out BigInteger count, out BigInteger first)
    {
        count = first = 0;
        try
        {
            if (LiteralProduct(plan, budget, out count, out first)) return true;
            var solver = new Algebra(budget);
            var p = solver.Build(plan);
            var numerator = solver.Sum(p.P, plan.FreeBits);
            count = numerator >> p.Shift;
            if ((count << p.Shift) != numerator) throw new InvalidOperationException("Nonintegral algebraic count.");
            if (count < 0 || count > plan.End) throw new InvalidOperationException("Algebraic count outside domain.");
            if (witness && count > 0) first = solver.Witness(p.P, plan.FreeBits);
            budget.Check();
            return true;
        }
        catch (TooLarge) { return false; }
    }
}
