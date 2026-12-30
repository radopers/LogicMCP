# LogicMCP network language · draft 0.2

A program describes a finite network of wires and reusable cells. Give the network input values to evaluate it. Leave some inputs free and ask for particular outputs to turn the same network into a constraint problem. Both requests use the same source.

Start with [the adder](examples/FullAdder.logic), then try [word operations](examples/WordOps.logic), [a faulty countdown display](examples/Countdown.logic), [Luna's palindrome detector](examples/PalCount.logic), the Golomb ruler with [binary distances](examples/GolombRuler.logic) or [BLB bitmaps](examples/GolombRulerBLB.logic), and [the SHA-256 forward test](examples/SHA256.logic). See the [walkthrough](Examples.md), [grammar](Grammar.ebnf) and [conformance cases](Conformance.md).

**New in 0.2.** Cells with a single output can appear in expressions. The compiler can infer parameters from input shapes. The [standard library](lib/std.logic) defines `mux`, `oneHot` and `allDistinct` in LogicMCP. Existing ruler source works unchanged. This draft adds `shl`, `rotl`, `const(...)` and selection on expression results. See the [previous draft](0.1/LogicMCP.md) and [design review](DesignReview-0.1.md).

## Read a cell

```text
CELL FullAdder(A, B, Cin) -> (Sum, Cout) {
    Sum  = A ^ B ^ Cin
    Cout = (A & B) # (Cin & (A ^ B))
}

TOP FullAdder
```

Inputs go on the left of `->`, outputs on the right. An unadorned port is one bit. Each equation connects a wire permanently. Equations can appear in any order. The example has two outputs and no private wires.

Write one statement per line. Continue long expressions inside parentheses or square brackets. Put the opening brace on the header line and the closing brace on its own line. Indentation is for readers. Names are case sensitive. Use `//` for comments because `#` means OR.

## Build a larger cell

Insert this definition after the first cell and replace its `TOP` line with the one below.

```text
CELL Add<N>(A[N], B[N], Cin) -> (Sum[N], Cout) {
    WIRE carry[N+1]
    carry[0] = Cin
    FOR i IN 0..N-1 {
        USE F[i] = FullAdder(A[i], B[i], carry[i])
        Sum[i] = F[i].Sum
        carry[i+1] = F[i].Cout
    }
    Cout = carry[N]
}

TOP Add<4>
```

`N` fixes the size before evaluation. `Add<4>` creates four named instances. The same definition works for `Add<32>`. With `A = 7`, `B = 1`, `Cin = 0`, the carries from index 0 through 4 are `0, 1, 1, 1, 0`. Follow `Add.F[2].Cout` to see why bit 3 of the sum lights up.

## Programs and libraries

A program has exactly one entry file ending in `TOP`. It can contain its own cells or select a cell supplied by a library. A library file contains one or more cells and no `TOP`. The host supplies [lib/std.logic](lib/std.logic) exactly once, alongside any project libraries explicitly provided with the entry. No imports, filesystem search or file ordering are required. For example, an entry file containing just `TOP mux<8>` is valid.

Collect all cell definitions before resolving calls. They share a single case-sensitive namespace. Reject duplicate cell names even across libraries, report both source locations and never silently replace a standard cell. Names of built-ins and keywords are reserved as listed in the grammar. A cell name and a local signal use separate namespaces. Resolve a bare name as a local value and a call as a cell or built-in. Parse all sources and check names, arities and cell recursion throughout. Check concrete dimensions, drivers and bit cycles for the instances reachable from `TOP`.

| Standard cell | Inputs | Output |
|---|---|---|
| `mux<W>` | A selector bit and two W-bit words a and b | `y[W]` selects a for 0 and b for 1 |
| `oneHot<W>` | One W-bit word | `ok` is 1 exactly when one bit is set |
| `allDistinct<N,W>` | An array of N words, each W bits wide | `ok` is 1 when no two words match, including the singleton case |

### Two ways to call a cell

```text
CELL SelectByte(sel, a[8], b[8]) -> (value[8], single) {
    value = mux(sel, a, b)
    single = oneHot(value)
}

TOP SelectByte
```

`mux` chooses a when sel is zero and b when sel is one. Here the input words determine W = 8. Each expression call creates an anonymous instance and yields its only output. Use a named instance for multiple outputs, an explicit parameter list or a stable inspection path. The following two lines can replace the first equation above.

```text
USE pick = mux<8>(sel, a, b)
value = pick.y
```

`USE pick = mux(sel, a, b)` also infers W. Calls always bind inputs positionally. Parentheses are required even for zero inputs. Expression calls omit angle brackets. This keeps `<` and `>` unambiguous in comparisons.

### Parameter inference

1. At `TOP`, supply every parameter explicitly. At `USE`, either supply the full positional list or omit it. A cell without parameters takes no angle brackets.
2. For an omitted list, match each input declaration against the argument shape. A dimension that is a bare parameter binds directly. Thus `x[N][W]` receiving ten five-bit words binds N = 10 and W = 5. Each occurrence must agree. An unadorned bit has width one.
3. Array lengths and fixed word widths give exact bindings. A word made only of unsized literals and width-preserving operations gives a minimum width. Prefer any exact binding and check that all literals fit. With only minimums, use the largest. Thus `mux(sel, byte, 0)` chooses eight bits for an eight-bit byte. Two typed words of widths four and eight conflict.
4. Evaluate remaining dimensions such as `N+1` after binding and check every input shape. Never invert a formula, infer from a result destination or guess an unused parameter. If a parameter remains unbound, request an explicit `USE`. For example, K in `WordOps<W,K>` only controls the wiring. Use `USE op = WordOps<8,2>(x, right, wrap)`.

This rule is local to a call. A nested cell call resolves its own inputs first. Its declared output then has a fixed shape. For example, `mux(sel, 0, 1)` produces one bit. Connecting it directly to an eight-bit destination is a width error. Name an explicit `mux<8>` instance to request eight.

## Values and shapes

| Declaration | Meaning | Example read |
|---|---|---|
| `enable` | One bit, equivalent to `enable[1]` in a declaration | `enable` |
| `word[32]` | One unsigned 32-bit word | `word[0]` is the least significant bit |
| `gap[4][3]` | Four unsigned 3-bit words | `gap[2]` is the third gap |
| `state[65][8][32]` | 65 groups of eight 32-bit words | `state[1][0]` is the first word after one step |

The last dimension is the word width. All preceding dimensions are array lengths. All dimensions must be positive. Indices start at zero. A declaration gives sizes, a reference selects elements. A slice `word[7:4]` includes both ends, with source bit 4 becoming result bit 0. Require `width > high >= low >= 0`. Slices are read-only. A selector can follow any value of the appropriate shape, including `(A ^ B)[0]`, `mux(sel, a, b)[7:4]` and `[a, b][1]`. Apply selectors left to right. Only a named instance can precede a dot, and only an output name can follow it.

Use decimal, `0b` binary or `0x` hex for nonnegative literals. A literal takes the expected word width if one is known and must fit. Otherwise its width is the minimum needed for its value, at least one bit. Leading zeros do not set the width. To force a width, write `WIRE mask[32]` followed by `mask = 0xff`.

Array literals such as `[a, b, c]` put the first element at index 0. Elements have identical shapes. An array of bits and a packed word are distinct shapes. Use explicit element wiring to convert between them.

## Expressions

Operators bind from top to bottom. Binary operators at the same level associate left to right. Comparisons cannot be chained.

| Strongest first | Result |
|---|---|
| `.`, `[i]`, `[high:low]`, built-in calls, parentheses | Select or group |
| `!` | Invert every bit |
| `+`, `-` | For W-bit words, add or subtract modulo 2ᵂ |
| `==`, `!=`, `<`, `<=`, `>`, `>=` | Compare unsigned words, return one bit |
| `&` | Bitwise AND |
| `^` | Bitwise XOR |
| `#` | Bitwise OR |

`=` connects a destination to a value of exactly the same shape. Operands of a binary operator must be words of equal width. There is no implicit extension, truncation or broadcast of a one-bit signal. Adding two 4-bit words produces a 4-bit result, so connecting that sum to a 5-bit destination is an error. To retain the carry use `zext(A, 5) + zext(B, 5)`.

**Width resolution.** Work within one defining equation or call argument at a time. Propagate expected widths through parentheses, complement, word arithmetic, bitwise operators, shifts and rotations. All operands in this group have the same width except static counts. Unify the destination, any typed inputs and fixed results. Reject conflicting widths. When no width is fixed use the largest minimum width of the group's literals. Check that each literal fits before applying any word operation.

Comparisons return one bit and start a fresh shared width group for their operands. Determine the input shapes of reductions, `cat`, `zext` and selectors independently of the destination. An array supplies the same expected element shape to every element, including comprehension results. When unconstrained, unify all element shapes before defaulting literal widths. Thus `v = [1, 2]` gives two two-bit words. Reject ragged arrays.

On a four-bit destination `rotr(1, 1)` yields 8 and `!0` yields 15. An undeclared local `x = !0` instead fixes x to one bit. Resolve inferred locals from their definitions before using their shapes elsewhere. Require an explicit `WIRE` when a circular shape dependency prevents inference.

### Built-ins

| Built-in | Definition |
|---|---|
| `zext(x, W)` | Pad with high zeros to width W. Reject narrowing. |
| `cat(a, b)` | Join words with a in the high bits and b in the low bits. |
| `shl(x, k)`, `shr(x, k)` | Shift left or right. Fill with zero and discard bits leaving the word. For k at least the width return zero. |
| `rotl(x, k)`, `rotr(x, k)` | Rotate left or right by k modulo the width. |
| `all(v)`, `any(v)`, `parity(v)` | Reduce a word or a one-dimensional array of bits using AND, OR or XOR. |
| `clog2(n)` | Compile-time only. Smallest integer k ≥ 0 with 2ᵏ ≥ n, for n ≥ 1. |
| `const(e)` | Compute an exact static expression and use its nonnegative result as a word literal. |

The arguments W and k must be static, with W positive and k nonnegative. For a size-changing built-in, determine input widths independently of the result. For example `cat(1, 0)` is two bits. The compiler can express every operation above with wires and Boolean gates. A backend may keep a word operation intact.

### Static and word arithmetic

Sizes, selectors, generator bounds, parameter lists at calls, shift counts and the contents of `const(...)` use exact integers. They can contain literals, parameters, enclosing indices, parentheses, `+`, `-`, `*` and `clog2`. Multiplication binds more tightly than addition and subtraction. Allow negative intermediate values. Require nonnegative final indices, counts and parameter arguments. Generator bounds may be negative. Runtime signals cannot determine sizes or indices.

In word expressions a bare parameter or loop index acts as a literal and must be nonnegative. For N = 4, driving a two-bit port with `N - 1` fails because 4 does not fit. Writing `const(N - 1)` computes 3 first and succeeds. Use `const(clog2(N))` to expose a computed size as data.

## Repetition and local names

- A cell needs at least one output. It may have zero inputs. Inputs, outputs, parameters, wires, instances and loop indices in a cell share one local namespace. A port or private wire can be read anywhere in its scope. Only declared outputs cross a cell boundary.
- Collect names from outer scopes to inner scopes before connecting equations. For each block, collect explicit declarations and all whole-name destinations together, regardless of statement order. An undeclared whole-name destination such as `choose = (e & f) ^ (!e & g)` introduces a private wire in that block only when no visible declaration or outer destination already supplies the name. Indexed writes require a port or `WIRE`. This makes moving an outer declaration below a loop harmless.
- `FOR i IN lo..hi` generates one copy per integer, **both endpoints included**. If hi is smaller than lo it generates no copies. Each copy has its own private locals. An assignment to a visible outer wire connects that wire. Loop variables and declarations cannot shadow visible names.
- `USE name = Cell(...)` names a child. Read its outputs as `name.port`. At cell level the instance name is unindexed. Inside a loop, use `USE F[i] = ...` to create an indexed family in the cell. Give exactly the enclosing loop indices in order, for example `F[i][j]` in two nested loops. The index tuple must be unique. A family belongs to one USE site. References to absent members are errors.
- A comprehension such as `[gap[i] != 0 FOR i IN 0..G-1]` constructs an array. Clauses nest from left to right. Each index is visible in later clauses and in the element expression. The rightmost index changes fastest. Inner ranges may depend on outer indices. The result has one outer dimension with one element per generated tuple. Empty arrays are invalid. A loop with no copies creates no drivers and performs no index accesses.

## Hierarchy and validity

Inspection paths start with the selected cell name. Examples include `Add.F[2].Sum`, `GolombRuler.mark[3]` and `SHA256abc.step[0].choose`. An inspector may follow instances recursively and see private wires. Source expressions can only access their own signals and immediate child outputs. For a loop-local wire, insert `$forN[i]` before its name in the inspection path. Number FOR blocks from zero within their enclosing block, in source order. Comprehensions do not add blocks. For example `SHA256abc.schedule.$for1[16].x` is the first expanded schedule input. Indexed instances already carry their indices and need no loop prefix.

After expansion every bit of every output and private wire needs exactly one driver. Reject writes to inputs, overlapping writes, missing drivers, duplicate names, unknown references, invalid shapes, out-of-range selectors, recursive cell instantiation and combinational cycles. Report the source location, offending expression and expected shape or conflicting definition. Include the expanded instance path and loop indices when available.

**Check bit dependencies before optimization.** Trace named and anonymous cell ports through their definitions. Use the following structural edges even when identities or constant folding could remove them.

| Operation | Inputs to each result bit |
|---|---|
| Literal or zero fill | None |
| Selection, extension, concatenation, shift or rotation | The mapped input bit, if present |
| Complement or bitwise binary operation | Corresponding bit of each operand |
| Addition or subtraction, bit i | Bits 0 through i of each operand |
| Comparison or reduction | All operand bits |

Reject any directed cycle, including unused private feedback. With `WIRE x[4]`, the equation `x = shr(x, 1)` is legal. Its highest bit is zero and the others form a chain. The equation `x = x & 0` is illegal because each bit reads itself. A later optimizer must not change which networks are accepted.

There is no clock in 0.2. Model a bounded sequence with `state[t+1]` driven from `state[t]`, or expose current state as an input and next state as an output. The host can retain values between evaluations.

## Boundary with the engine

There is **no fixed ceiling on the number of unknowns in the language**. Every instantiated network is finite. A free input bit has one identity shared by all of its uses. For example, this network can describe 10,000 free inputs with a single equation.

```text
CELL Every<N>(A[N]) -> (ok) {
    ok = all(A)
}

TOP Every<10000>
```

For `ok = 1` every input must be 1. Returning every assignment for `ok = 0` would require 2¹⁰⁰⁰⁰ − 1 results. The host should limit expansion, memory, time and output separately. A resource limit or interrupted search never establishes that a solution is impossible.

Keep a hierarchy for inspection and a shared, acyclic graph for evaluation. The graph can assign input IDs as needed. No syntax depends on a 32-, 64- or 256-bit unknown mask. The algebraic engine can choose `!A` and `xA` factors, compression rules and multiplication algorithms internally. In source, `!A` always means bitwise complement and `xA` is an ordinary identifier.

Standard cells follow the same expansion rules as user cells. Version 0.2 needs no special implementation of a library call. Reusing a cell's wiring and precomputing a polynomial for its outputs are separate decisions. A later experiment can compare substitution against evaluation on the connected graph, measuring intermediate term counts, memory and time. The language makes no assumption about which wins.

For a future comparison, give brute force and AlgebraicBoolean identical input bindings, constraints and output requirements. In a race for one witness, verify it by forward evaluation before stopping the other worker. In a benchmark, let each finish or hit its budget and record time, peak memory and completion independently. A first witness says nothing about whether enumeration is complete.
