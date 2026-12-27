# LogicMCP 0.1 design review

This note summarizes an independent GPT-6.3 Astra review of the [0.1 language](0.1/LogicMCP.md) and [0.1 grammar](0.1/Grammar.ebnf), followed by additional checks and a library experiment. See [0.2](LogicMCP.md) for the subsequent design.

## Astra's assessment

**The design is implementable and can express every finite acyclic Boolean circuit.** AND and NOT alone are functionally complete. Named wires allow fan-out and named instances give the network hierarchy. Word operations and loops help authors express large circuits compactly.

A finite state machine can expose current state and next state as ports. A host can step it, or the author can unroll a fixed number of steps. Native clocks, feedback and guarantees about the exact post-optimization gate layout would require additional semantics.

### Decisions to make before writing the compiler

| Issue | Small test | Recommended rule |
|---|---|---|
| Literal widths | A four-bit output receives `rotr(1, 1)` | Carry the expected width through a width-preserving call. The result is 8. |
| Array inference | `v = [1, 2]` | Give the literals a shared two-bit element width. Require a declaration when the shape is ambiguous. |
| Static versus word arithmetic | For N = 4, a two-bit output receives `N-1` | Distinguish exact static arithmetic from word arithmetic. Provide an explicit way to compute the static result 3 before testing whether it fits. |
| Dependency analysis | For four-bit x, compare `x = shr(x, 1)` with `x = x & 0` | The first has a zero at the high end and no bit cycle. The second has structural feedback. Check bit dependencies before optimization, including across cell boundaries. |
| Scope | A loop writes a wire whose declaration follows it | Collect declarations and implicit local names for the entire scope before resolving assignments. Reordering equations must preserve meaning. |
| Selection | `(A ^ B)[0]` | Draft 0.1 accepts selectors only on references. Consider allowing them on any appropriately shaped expression. |
| Libraries | A reusable cell file has no natural `TOP` | Allow the host to combine cell-only sources and one entry point. Reject duplicate names. Keep named `USE` for inspection and multiple outputs. Consider expression calls for single-output cells. |

For AI authors, prioritize one spelling per operation, short diagnostics with the source location and expected shape, and small examples of both accepted and rejected programs. Include `Add<1>`, singleton distinctness and shift counts equal to the width in conformance tests.

## Which operations belong where?

The review recommends a complete set of static shifts and rotations. For a four-bit input `1001`, these examples show the proposed boundary behavior.

| Operation | Count 1 | Count 4 | Count 5 |
|---|---|---|---|
| `shl` | 0010 | 0000 | 0000 |
| `shr` | 0100 | 0000 | 0000 |
| `rotl` | 0011 | 1001 | 0011 |
| `rotr` | 1100 | 1001 | 1100 |

Draft 0.1 already has `shr` and `rotr`. Add `shl` and `rotl`. An unknown call to `ror` could suggest `rotr`. All four operations are fixed wiring when the count is static. A signal-controlled shift needs selection logic and makes a useful library cell.

**A useful division of responsibility**

- **Core operations** cover Boolean logic, word arithmetic, comparison, indexing, concatenation, extension, shifts and rotations. Keep reductions and the static size helper `clog2` readily available.
- **Library cells** describe reusable circuits such as a multiplexer, a priority encoder or an adder exposing carry and overflow. Multiple implementations can coexist.
- **Optimized library operations** have a portable definition and may also have a faster implementation in a particular engine. The author can use one name in either case. `allDistinct` is a good candidate.

## Additional experiment with a library cell

Here is a definition expressible with the existing cell syntax. The first word is always fresh. Each later word must differ from all preceding words.

```text
CELL Distinct<N, W>(x[N][W]) -> (ok) {
    WIRE fresh[N]
    fresh[0] = 1
    FOR j IN 1..N-1 {
        fresh[j] = all([x[i] != x[j] FOR i IN 0..j-1])
    }
    ok = all(fresh)
}
```

For N = 1, the loop generates no copies and the result is true. This avoids an empty comprehension. The underlying formula matched set-based uniqueness on all 21,844 arrays of one through seven two-bit words in an independent Python check.

For the five-mark example, the explicit call is `USE check = Distinct<10, 5>(distances)`. A generic caller would have to supply the distance count G × (G + 1) / 2, and the current static grammar lacks division. A practical improvement is to infer N and W from the actual array shape when both are uniquely determined. Keeping `allDistinct(distances)` available until library calls are equally convenient preserves the readability of the ruler.

## How generic is the ruler?

For N ≥ 2 marks and a positive length limit L, choose G = N − 1 and B = ceil(log₂(L + 1)). This covers every possible positive gap through L. The current syntax already accepts this seven-mark selection.

```text
TOP GolombRuler<7-1, clog2(25+1), 25>
```

That gives five bits per gap. The original BLB choice uses four bits, saving six input bits across six gaps. To test whether that restriction loses solutions, an independent check enumerated all increasing mark positions starting at zero with final position at most L. Reflections count separately.

| Marks | Limit | Gap bits tested | Valid with those bits | Valid without a gap cap |
|---:|---:|---:|---:|---:|
| 3 | 5 | 2 | 6 | 8 |
| 4 | 6 | 2 | 2 | 2 |
| 5 | 11 | 3 | 4 | 4 |
| 6 | 17 | 3 | 8 | 8 |
| 7 | 25 | 4 | 10 | 10 |

The first row loses gaps `[1, 4]` and `[4, 1]`. All four historical settings preserve every solution at their stated limits. For L = 0, use at least one gap bit. No positive-gap ruler with two or more marks can fit. A single mark would require a separate degenerate case because the language disallows empty arrays.

The cell verifies a candidate. A solver can request `valid = 1` to find a ruler. Establishing the shortest length also requires proving that no shorter ruler exists.
