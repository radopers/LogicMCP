using System.Numerics;
using LogicMCP.Language;
namespace LogicMCP.Solvers;

public enum Strategy { Auto, BruteForce, Algebraic }
public enum Answer { One, Exists, Count, All, Table }
public record Position(BigInteger Next, BigInteger Count);
public record Outcome(Position Position, string? Stop);

public static class Search
{
    // Returning false from accept means the row did not fit. The continuation
    // must resume at that very row, whereas a full page resumes AFTER it.
    public static Outcome Run(Evaluation plan, Answer answer, Position start, int pageSize,
        Func<int, bool> accept, Budget budget, Strategy strategy = Strategy.Auto)
    {
        BigInteger next = start.Next, count = start.Count;
        int rows = 0;
        Outcome Stop(string? why) => new(new(next, count), why);
        try
        {
            budget.Check();
            bool single = answer is Answer.One or Answer.Exists;
            bool countOnly = answer == Answer.Count;
            if (plan.Target == 0) return Stop(null);
            if (plan.Target == 1 && countOnly) return new(new(plan.End, plan.End), null);

            // Algebraic counting integrates each term over the entire Boolean
            // cube. Large intermediate expressions fall back to bit parallelism.
            if ((countOnly || single) && strategy != Strategy.BruteForce &&
                (strategy == Strategy.Algebraic || plan.FreeBits >= 16))
            {
                if (Algebra.TrySolve(plan, single, budget, out var total, out var first))
                {
                    if (countOnly || total == 0) return new(new(plan.End, total), null);
                    int lane = (int)(first & 63);
                    if ((plan.Run(first & ~63) & (1UL << lane)) == 0)
                        throw new InvalidOperationException("The algebraic witness failed forward evaluation.");
                    if (!accept(lane)) return Stop("output");
                    return new(new(first + 1, 1), null);
                }
                // An explicitly selected solver must never report another
                // engine's work as its own in a race or benchmark.
                if (strategy == Strategy.Algebraic) return Stop("expansion");
            }
            BigInteger block = next & ~63;
            while (block < plan.End)
            {
                budget.Tick();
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
