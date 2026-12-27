# LogicMCP network language · draft 0.1

A file describes a finite network of wires and reusable cells. Give the network input values to evaluate it. Leave some inputs free and ask for particular outputs to turn the same network into a constraint problem. Both requests use the same source.

Start with [the adder](examples/FullAdder.logic), then try [the Golomb ruler](examples/GolombRuler.logic) and [the SHA-256 forward test](examples/SHA256.logic). The [worked examples](Examples.md) include expected results. The [grammar](Grammar.ebnf) is for the future parser.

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

## Values and shapes

| Declaration | Meaning | Example read |
|---|---|---|
| `enable` | One bit, equivalent to `enable[1]` in a declaration | `enable` |
| `word[32]` | One unsigned 32-bit word | `word[0]` is the least significant bit |
| `gap[4][3]` | Four unsigned 3-bit words | `gap[2]` is the third gap |
| `state[65][8][32]` | 65 groups of eight 32-bit words | `state[1][0]` is the first word after one step |

The last dimension is the word width. All preceding dimensions are array lengths. All dimensions must be positive. Indices start at zero. A declaration gives sizes, a reference selects elements. A slice `word[7:4]` includes both ends, with source bit 4 becoming result bit 0. Require `width > high >= low >= 0`. Slices are read-only.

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

`=` only connects a destination to a value. All word operations preserve width except comparisons and explicit size changes. Operands of a binary operator must have equal widths. There is no implicit extension, truncation or broadcast of a one-bit signal. For example, adding two 4-bit words gives a 4-bit result even when the destination is 5 bits. To retain the carry use `zext(A, 5) + zext(B, 5)`.

**Width resolution.** A typed wire, port or built-in result fixes its own width. Within a connected group of width-preserving operations, unify known widths first. For a group containing only constants, use the destination width if available, otherwise the largest minimum literal width in that group. A comparison starts a fresh group for its operands. Array elements share an expected shape. Reject incompatible widths, including a result that does not fit its destination shape. Thus `!0` assigned directly to a 4-bit port yields 15, while a private `x = !0` with no declaration creates a one-bit wire. A later use cannot widen it.

| Built-in | Definition |
|---|---|
| `zext(x, W)` | Pad with high zeros to width W. Reject narrowing. |
| `cat(a, b)` | Join words with a in the high bits and b in the low bits. |
| `shr(x, k)` | Logical right shift, fill with zeros. For k at least the width return zero. |
| `rotr(x, k)` | Rotate right by k modulo the width. |
| `all(v)`, `any(v)`, `parity(v)` | Reduce a word or a one-dimensional array of bits using AND, OR or XOR. |
| `allDistinct(v)` | One bit, true if every pair of words in a one-dimensional array differs. A singleton passes. |
| `clog2(n)` | Compile-time only. Smallest integer k ≥ 0 with 2ᵏ ≥ n, for n ≥ 1. |

The arguments W and k must be static, with W positive and k nonnegative. For a size-changing built-in, determine input widths independently of the result. For example `cat(1, 0)` is two bits. The compiler can express every operation above with wires and Boolean gates. A backend may keep a word operation intact.

## Repetition and local names

- A file contains one or more `CELL` definitions and ends with one `TOP` selection. Cell names are unique and may be referenced before their definitions. Inputs may be empty. A cell must have at least one output.
- Parameters in angle brackets are positional nonnegative integers. Arguments to a cell in parentheses are positional network values. Both lists must match their declarations exactly. Omit angle brackets for an unparameterized cell.
- Sizes, indices, bounds and parameter arguments use exact compile-time integers. They may use earlier enclosing loop indices, parameters, literals, parentheses, `+`, `-`, `*` and `clog2`. There is no word overflow here. A static value used as data, such as `Limit` in a comparison, follows the literal fit rules. Runtime signals cannot determine network size or indexing.
- A bare equation such as `choose = (e & f) ^ (!e & g)` introduces a private wire if its destination is new. Declare `WIRE` for a fixed shape or a wire driven in pieces. A wire can also be read from an output port. Only declared outputs cross a cell boundary.
- `FOR i IN lo..hi` generates one copy per integer, **both endpoints included**. If hi is smaller than lo it generates no copies. Each copy has its own private locals. An assignment to a visible outer wire connects that wire. Loop variables and declarations cannot shadow visible names.
- `USE name = Cell(...)` names a child. Read its outputs as `name.port`. At cell level the instance name is unindexed. Inside a loop, use `USE F[i] = ...` to create an indexed family in the cell. Give exactly the enclosing loop indices in order, for example `F[i][j]` in two nested loops. The index tuple must be unique. A family belongs to one USE site. References to absent members are errors.
- A comprehension such as `[gap[i] != 0 FOR i IN 0..G-1]` constructs an array. Further clauses nest from left to right. The rightmost index changes fastest. Inner ranges may depend on outer indices. The result has one outer dimension with one element per generated tuple. Empty arrays are invalid in this draft.

## Hierarchy and validity

Inspection paths start with the selected cell name. Examples include `Add.F[2].Sum`, `GolombRuler.mark[3]` and `SHA256abc.step[0].choose`. An inspector may follow instances recursively and see private wires. Source expressions can only access their own signals and immediate child outputs. For a loop-local wire, insert `$forN[i]` before its name in the inspection path. Number FOR blocks from zero within their enclosing block, in source order. Comprehensions do not add blocks. For example `SHA256abc.schedule.$for1[16].x` is the first expanded schedule input. Indexed instances already carry their indices and need no loop prefix.

After expansion every bit of every output and private wire needs exactly one driver. Reject writes to inputs, overlapping writes, missing drivers, duplicate names, unknown references, invalid shapes, out-of-range selectors, recursive cell instantiation and combinational cycles. Check cycles at bit level across cell boundaries. The adder's carry chain is legal because each bit depends on earlier bits. A rule rejecting any wire that mentions itself would incorrectly reject it.

There is no clock in 0.1. Model a bounded sequence with `state[t+1]` driven from `state[t]`, or expose current state as an input and next state as an output. The host can retain values between evaluations.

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

For a future comparison, give brute force and AlgebraicBoolean identical input bindings, constraints and output requirements. In a race for one witness, verify it by forward evaluation before stopping the other worker. In a benchmark, let each finish or hit its budget and record time, peak memory and completion independently. A first witness says nothing about whether enumeration is complete.
