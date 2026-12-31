using System.Numerics;
using LogicMCP.Core;
using LogicMCP.Language;
namespace LogicMCP.Solvers;

/// <summary>Multilinear polynomials in positive literals only. Keys are sets of
/// variables. The reference and adaptive versions differ only in multiplication.</summary>
internal sealed class BaseAlgebra(Evaluation plan, Budget budget, bool fast)
{
    sealed class Poly : Dictionary<BigInteger, BigInteger> { }
    const int MaxTerms = 131072;
    const int DenseBits = 16;

    void Add(Poly p, BigInteger mask, BigInteger coefficient)
    {
        budget.Tick();
        if (coefficient.IsZero) return;
        if (p.TryGetValue(mask, out var c)) coefficient += c;
        if (coefficient.IsZero) p.Remove(mask);
        else p[mask] = coefficient;
        if (p.Count > MaxTerms) throw new LimitException("expansion");
    }

    Poly Product(Poly a, Poly b)
    {
        long pairs = (long)a.Count * b.Count;
        if (fast && pairs >= 128 && Math.Min(a.Count, b.Count) > 2 && TryDense(a, b, pairs) is Poly product)
            return product;
        var result = new Poly();
        foreach (var (i, x) in a)
            foreach (var (j, y) in b)
                Add(result, i | j, x * y);
        return result;
    }

    // Limit the transform to the support of this gate, even if the circuit
    // has many more inputs. Sparse products keep the exact pair loop above.
    Poly? TryDense(Poly a, Poly b, long pairs)
    {
        BigInteger support = 0;
        foreach (var key in a.Keys) { budget.Tick(); support |= key; }
        foreach (var key in b.Keys) { budget.Tick(); support |= key; }
        int n = (int)BigInteger.PopCount(support);
        if (n > DenseBits || pairs < ((long)n + 2) * (1 << n) / 2) return null;

        int length = 1 << n;
        budget.Check(length * 8L);
        bool contiguous = support == length - 1;
        BigInteger[]? masks = null;
        if (!contiguous)
        {
            masks = new BigInteger[length];
            for (int bit = 1; bit < length; bit <<= 1)
            {
                var original = support & -support;
                support ^= original;
                for (int j = 0; j < bit; j++) { budget.Tick(); masks[bit + j] = masks[j] | original; }
            }
        }
        BigInteger Key(int index) => masks == null ? index : masks[index];
        int[] left = new int[length], right = new int[length];
        for (int i = 0; i < length; i++)
        {
            budget.Tick();
            var key = Key(i);
            left[i] = (int)a.GetValueOrDefault(key);
            right[i] = (int)b.GetValueOrDefault(key);
        }
        Transform(left, false);
        Transform(right, false);
        for (int i = 0; i < length; i++)
        {
            budget.Tick();
            if ((uint)left[i] > 1 || (uint)right[i] > 1)
                throw new InvalidOperationException("Non-Boolean gate value.");
            left[i] *= right[i];
        }
        Transform(left, true);
        var result = new Poly();
        for (int i = 0; i < length; i++)
        {
            budget.Tick();
            if (left[i] != 0) result.Add(Key(i), left[i]);
        }
        plan.DenseProducts++;
        return result;
    }

    // Subset zeta and inverse (Möbius). At every stage each entry is a
    // difference of sums of at most 2^16 Boolean values. Never use this
    // bounded representation on arbitrary integer polynomials.
    void Transform(int[] values, bool inverse)
    {
        for (int bit = 1; bit < values.Length; bit <<= 1)
        {
            budget.Check();
            for (int start = 0; start < values.Length; start += 2 * bit)
                for (int j = start; j < start + bit; j++)
                    values[j + bit] = checked(values[j + bit] + (inverse ? -values[j] : values[j]));
        }
    }

    Poly Build()
    {
        var needed = plan.TargetCone();
        var gates = plan.Gates;
        var values = new Poly[gates.Length];
        values[0] = new();
        values[1] = new() { [0] = 1 };
        for (int i = 2; i < gates.Length; i++)
        {
            if (!needed[i]) continue;
            budget.Tick();
            var g = gates[i];
            if (g.Op == Op.Input)
            {
                values[i] = new() { [BigInteger.One << g.A] = 1 };
                continue;
            }
            var a = values[g.A];
            var b = values[g.B];
            if (g.Op == Op.And) { values[i] = Product(a, b); continue; }
            var p = values[i] = new Poly();
            if (g.Op == Op.Not)
            {
                Add(p, 0, 1);
                foreach (var (m, c) in a) Add(p, m, -c);
                continue;
            }
            // OR = a+b-ab, XOR = a+b-2ab
            int scale = g.Op switch { Op.Or => -1, Op.Xor => -2, _ => throw new InvalidOperationException() };
            foreach (var (m, c) in a) Add(p, m, c);
            foreach (var (m, c) in b) Add(p, m, c);
            foreach (var (m, c) in Product(a, b)) Add(p, m, c * scale);
        }
        return values[plan.Target];
    }

    // A fixed zero kills any monomial containing it. Fixed ones contribute
    // no factor. All remaining variables outside the monomial are free.
    BigInteger Sum(Poly p, BigInteger zeros, int remaining)
    {
        BigInteger total = 0;
        var free = (BigInteger.One << remaining) - 1;
        foreach (var (mask, c) in p)
        {
            budget.Tick();
            if ((mask & zeros).IsZero)
                total += c << (remaining - (int)BigInteger.PopCount(mask & free));
        }
        if (total.Sign < 0 || total > free + 1) throw new InvalidOperationException("Invalid base count.");
        return total;
    }

    public (BigInteger Total, BigInteger First) Solve(bool witness)
    {
        var p = Build();
        var total = Sum(p, 0, plan.FreeBits);
        BigInteger first = 0, zeros = 0;
        if (witness && total > 0)
            for (int i = plan.FreeBits - 1; i >= 0; i--)
            {
                budget.Tick();
                var bit = BigInteger.One << i;
                if (Sum(p, zeros | bit, i) > 0) zeros |= bit;
                else first |= bit;
            }
        budget.Check();
        return (total, first);
    }
}
