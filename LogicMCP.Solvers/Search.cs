using System.Numerics;
using LogicMCP.Language;
using LogicMCP.Core;
namespace LogicMCP.Solvers;

public enum Strategy { Auto, BruteForce, Algebraic, Base, BaseFast }
public enum Answer { One, Exists, Count, All, Table }
public record Position(BigInteger Next, BigInteger Count);
public enum Backend { Simplified, Algebraic, BitParallel, Fallback, Base, BaseFast }
public record Outcome(Position Position, string? Stop, Backend? Backend = null);

public static class Search
{
    // A heuristic only. Look at the actual goal after folding. Many free
    // inputs may be spectators, and a parity chain stays small even when wide.
    internal static Strategy Choose(Evaluation plan)
    {
        if (plan.FreeBits < 16) return Strategy.BruteForce;
        if (plan.Gates.Length <= 512)
        {
            var needed = plan.TargetCone();
            int inputs = 0, products = 0;
            for (int i = 2; i < needed.Length; i++)
            {
                if (!needed[i]) continue;
                switch (plan.Gates[i].Op)
                {
                    case Op.Input: inputs++; break;
                    case Op.And or Op.Or: products++; break;
                }
            }
            // At most 256 terms per gate, even in a dense product.
            if (inputs <= 8 && products > 1) return Strategy.BaseFast;
            if (products <= 1) return Strategy.Algebraic;
        }
        return plan.FreeBits < 20 ? Strategy.BruteForce : Strategy.Algebraic;
    }

    // Returning false from accept means the row did not fit. The continuation
    // must resume at that very row, whereas a full page resumes AFTER it.
    public static Outcome Run(Evaluation plan, Answer answer, Position start, int pageSize,
        Func<int, bool> accept, Budget budget, Strategy strategy = Strategy.Auto)
    {
        BigInteger next = start.Next, count = start.Count;
        int rows = 0;
        Backend? backend = null;
        Outcome Stop(string? why) => new(new(next, count), why, backend);
        try
        {
            budget.Check();
            bool single = answer is Answer.One or Answer.Exists;
            bool countOnly = answer == Answer.Count;
            backend = Backend.Simplified;
            if (plan.Target == 0) return Stop(null);
            if (plan.Target == 1 && countOnly) return new(new(plan.End, plan.End), null, backend);

            // For a single witness, the first block often settles the whole
            // query. Keep forced measurements on the requested engine.
            if (single && strategy == Strategy.Auto && plan.FreeBits >= 16 && next.IsZero)
            {
                var hits = plan.Run(0);
                budget.Check();
                if (hits != 0)
                {
                    backend = Backend.BitParallel;
                    int lane = BitOperations.TrailingZeroCount(hits);
                    if (!accept(lane)) return Stop("output");
                    return new(new(lane + 1, 1), null, backend);
                }
            }

            // Algebraic counting integrates each term over the entire Boolean
            // cube. Large intermediate expressions fall back to bit parallelism.
            var selected = !countOnly && !single ? Strategy.BruteForce :
                strategy == Strategy.Auto ? Choose(plan) : strategy;
            if (selected != Strategy.BruteForce)
            {
                BigInteger total, first;
                bool solved;
                if (selected is Strategy.Base or Strategy.BaseFast)
                {
                    bool fast = selected == Strategy.BaseFast;
                    // Keep the portable stats vocabulary stable.
                    backend = strategy == Strategy.Auto ? Backend.Algebraic : fast ? Backend.BaseFast : Backend.Base;
                    (total, first) = new BaseAlgebra(plan, budget, fast).Solve(single);
                    solved = true;
                }
                else
                {
                    backend = Backend.Algebraic;
                    solved = Algebra.TrySolve(plan, single, budget, out total, out first);
                }
                if (solved)
                {
                    if (countOnly || total == 0) return new(new(plan.End, total), null, backend);
                    int lane = (int)(first & 63);
                    if ((plan.Run(first & ~63) & (1UL << lane)) == 0)
                        throw new InvalidOperationException("The algebraic witness failed forward evaluation.");
                    if (!accept(lane)) return Stop("output");
                    return new(new(first + 1, 1), null, backend);
                }
                // An explicitly selected solver must never report another
                // engine's work as its own in a race or benchmark.
                if (strategy == Strategy.Algebraic) return Stop("expansion");
            }
            backend = backend == Backend.Algebraic ? Backend.Fallback : Backend.BitParallel;
            // A batch starts only on an aligned boundary. The scalar path
            // handles partial first blocks, wide counters and resume cursors.
            var batch = plan.AllowVectorBatches && Vector.IsHardwareAccelerated && plan.FreeBits is >= 10 and <= 63 &&
                plan.Target >= 2 && plan.Gates.Length <= 100000 ? new Evaluation.Batch(plan) : null;
            BigInteger block = next & ~63;
            while (block < plan.End)
            {
                budget.Tick();
                if (batch != null && next == block && ((ulong)block & (ulong)(Evaluation.Batch.Width - 1)) == 0)
                {
                    var hits = batch.Run((ulong)block);
                    if (countOnly || hits == Vector<ulong>.Zero)
                    {
                        if (countOnly)
                        {
                            int found = 0;
                            for (int i = 0; i < Vector<ulong>.Count; i++)
                                found += BitOperations.PopCount(hits[i]);
                            count += found;
                        }
                        next = block += Evaluation.Batch.Width;
                        continue;
                    }
                    int offset = 0;
                    while (hits[offset] == 0) offset++;
                    next = block += 64 * offset;
                }
                ulong matches = plan.Run(block);
                matches &= ulong.MaxValue << (int)(next - block);
                if (plan.FreeBits < 6) matches &= (1UL << (1 << plan.FreeBits)) - 1;
                if (countOnly) count += BitOperations.PopCount(matches);
                else while (matches != 0)
                {
                    budget.Check();
                    int lane = BitOperations.TrailingZeroCount(matches);
                    next = block + lane;
                    if (rows == pageSize) return Stop("page");
                    if (!accept(lane)) return Stop("output");
                    count++;
                    next++;
                    if (single) return Stop(null);
                    // Look ahead for small domains so an exactly full last page
                    // can report completion without an extra empty call.
                    if (++rows == pageSize && plan.End - next > 65536) return Stop("page");
                    matches &= matches - 1;
                }
                next = block += 64;
            }
            budget.Check();
            return Stop(null);
        }
        catch (LimitException e) { return Stop(e.Message); }
    }
}
