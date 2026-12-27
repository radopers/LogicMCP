# LogicMCP 0.2 conformance cases

These are acceptance criteria for the compiler. Each case starts from a fresh program with [std.logic](lib/std.logic) supplied exactly once. Diagnostic wording can vary. A useful diagnostic identifies the source, line, failing expression and relevant width, name or index.

## One small program with known outputs

```text
CELL Probe<N>() -> (r[4], last[2], different, bit0, zero[4], copy[4]) {
    r = rotr(1, 1)
    last = const(N - 1)
    v = [1, 2]
    different = allDistinct(v)
    bit0 = (r ^ 1)[0]
    zero = shr(zero, 1)
    FOR i IN 0..3 {
        tmp[i] = r[i]
    }
    WIRE tmp[4]
    copy = tmp
}

TOP Probe<4>
```

| Output | Expected value | What it tests |
|---|---|---|
| r | 8 | Destination width reaches the rotation input |
| last | 3 | Static subtraction happens before the two-bit fit check |
| different | 1 | v has shape [2][2], binding both library parameters |
| bit0 | 1 | A selector can follow a parenthesized expression |
| zero | 0 | A zero-filled bit chain has no cycle |
| copy | 8 | The outer declaration is visible above its source line |

## Rejections

Replace just the indicated equation in Probe for each independent test. All replacements have valid syntax. The compiler must reject them when it resolves names, shapes, drivers or dependencies.

| Replace the equation for | Replacement | Expected diagnostic detail |
|---|---|---|
| last | `last = N - 1` | Literal 4 needs three bits in a two-bit expression. Suggest `const(N - 1)`. |
| last | `last = const(r - 1)` | Signal r is unavailable in a static expression. |
| r | `r = rotr(1, last)` | Shift or rotation count must be static. |
| r | `r = ror(1, 1)` | Unknown cell ror. Suggest `rotr`. |
| r | `r = mux(bit0, zero, last)` | W receives incompatible widths 4 and 2. |
| zero | `zero = zero & 0` | A bit drives itself before any constant folding. |
| bit0 | `bit0 = (r ^ 1)[4]` | Index 4 exceeds the highest legal index 3. |
| different | `different = allDistinct([v[i] FOR i IN 1..0])` | Empty array. |
| copy | `copy[0] = tmp[0]` | Output bits 1 through 3 have no driver. |
| copy | `tmp[0] = 1` | Duplicate driver for tmp[0] in loop iteration 0, and copy is undriven. |

## Entry and library composition

Supply the following as a separate library in addition to std.logic.

```text
CELL Window<W, K>(a[W]) -> (y[W]) {
    y = shl(a, K)
}
```

Use this entry with the library in either source order.

```text
CELL Demo(a[4], b[4], sel) -> (y[4]) {
    USE p = Window<4,1>(a)
    y = mux(sel, p.y, b)
}

TOP Demo
```

- With a = 9 and b = 5 expect y = 2 when sel = 0 and y = 5 when sel = 1.
- Replace `Window<4,1>(a)` with `Window(a)`. W is 4, but K cannot be inferred. Require an explicit parameter list.
- Supply the Window library twice. Diagnose both definitions of Window.
- Remove the entry's TOP line. The remaining files are valid libraries individually, but the program lacks an entry point.
- Add a second entry containing `TOP mux<4>`. Reject two entry points.
- As the sole entry, `TOP mux<4>` is valid without local cells.

## Existing examples and boundaries

| Case | Expected |
|---|---|
| [Adder](examples/FullAdder.logic) with `TOP Add<1>`, A = B = Cin = 1 | Sum = 1 and Cout = 1 |
| `TOP allDistinct<1,3>` with x = [7] | ok = 1, no loop copies and no empty comprehension evaluated |
| `TOP oneHot<1>` | ok equals x for either input |
| [WordOps](examples/WordOps.logic) with x = 9 and W = 4 | For K = 0 all choices give 9. For K = 4 both shifts give 0 and both rotations give 9. For K = 5 both shifts give 0, left rotation gives 3 and right rotation gives 12. |
| [Ruler](examples/GolombRuler.logic) with `TOP GolombRuler<1,2,3>` | A zero gap fails and gaps 1, 2, 3 pass |
| [Ruler](examples/GolombRuler.logic) with `TOP GolombRuler<2,3,5>` | Eight ordered valid gap pairs, including [1,4] and [4,1] |
| [BLB ruler](examples/GolombRulerBLB.logic) with `TOP GolombRulerBLB<1,1,1>` | Gap 0 fails and gap 1 passes. No mapped sums are needed. |
| BLB ruler with `<4,7,11>` and gaps [1,0,4,2] | All columns pass, but positive = 0 and valid = 0 |
| BLB ruler with `<4,7,11>` and gaps [1,2,3,4] | Only allowed[2] fails because distance 3 occurs twice |
| BLB ruler with `<4,7,11>` and gaps [1,3,5,6] | All distances are unique. Both allowed[13] and allowed[14] fail the length bound. |
| BLB ruler with `<6,15,25>` and gaps [1,3,6,8,5,2] | triangle[1][4][6] = 1, triangle[5][0][24] = 1 and valid = 1 |
| BLB ruler with `<6,15,25>` and six gaps of 15 | triangle[5][0][89] = 1, allowed[89] = 0 and valid = 0 |

For more numeric cases see the [worked examples](Examples.md).
