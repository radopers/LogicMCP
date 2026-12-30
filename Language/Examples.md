# Reading the LogicMCP examples

These files are runnable in the [Windows workbench and MCP server](../README.md). Each entry uses [draft 0.2](LogicMCP.md) with the bundled [standard library](lib/std.logic). Open the source alongside this walkthrough.

| Source | Code lines | What one short description builds |
|---|---:|---|
| [FullAdder.logic](examples/FullAdder.logic) | 15 | Four connected one-bit cells with two outputs each |
| [WordOps.logic](examples/WordOps.logic) | 8 | A choice between shifting and rotating in either direction |
| [Countdown.logic](examples/Countdown.logic) | 22 | Find the broken segment on a countdown display from repeated readings |
| [PalCount.logic](examples/PalCount.logic) | 19 | A palindrome detector with a population count and a distance to the nearest palindrome |
| [GolombRuler.logic](examples/GolombRuler.logic) | 14 | A configurable ruler with 10 distances for five marks or 21 for seven |
| [GolombRulerBLB.logic](examples/GolombRulerBLB.logic) | 45 | The original BLB method with one-hot distance maps and mapped addition |
| [SHA256.logic](examples/SHA256.logic) | 64 | A fixed forward test with a schedule, 64 round instances and eight digest words |

Counts exclude comments, blank lines and shared library definitions. Sixteen lines of the SHA-256 file are the round constants alone.

## 1. Follow a carry

In [FullAdder.logic](examples/FullAdder.logic), read `USE F[i]` as making one copy for each bit. With `TOP Add<4>`, the last copy reads `A[3]`, `B[3]` and `carry[3]`. It drives `Sum[3]` and the final carry. Replace the 4 with 32 to build a 32-bit adder.

| A | B | Cin | Sum | Cout |
|---:|---:|---:|---:|---:|
| 7 | 1 | 0 | 8 | 0 |
| 15 | 0 | 1 | 0 | 1 |
| 15 | 15 | 1 | 15 | 1 |

For all 512 inputs the check is `Sum + 16 × Cout = A + B + Cin` in ordinary integer arithmetic.

## 2. Choose a word operation

[WordOps.logic](examples/WordOps.logic) separates a fixed wiring choice K from two live input bits. Set `right` for rightward movement and `wrap` to bring discarded bits back at the opposite end. The three calls to `mux` use the same definition from [std.logic](lib/std.logic). The compiler infers the word width each time.

```text
shifted = mux(right, shl(x, K), shr(x, K))
rotated = mux(right, rotl(x, K), rotr(x, K))
y = mux(wrap, shifted, rotated)
```

Try `TOP WordOps<4, 1>` and `x = 0b1001`. The output `single` detects exactly one set bit in y. The expression `(x ^ y)[0]` checks whether the low bit changed.

| right | wrap | Operation | y | single | changedLow |
|---:|---:|---|---|---:|---:|
| 0 | 0 | Shift left | 0010 | 1 | 1 |
| 1 | 0 | Shift right | 0100 | 1 | 1 |
| 0 | 1 | Rotate left | 0011 | 0 | 0 |
| 1 | 1 | Rotate right | 1100 | 0 | 1 |

## 3. Read the distance triangle

[GolombRuler.logic](examples/GolombRuler.logic) uses the adjacent gaps from the old LinearBoolean and BLB programs. The first mark is always at 0. The network reports the actual length even for invalid input. It accepts a ruler when every gap is positive, every distance is unique and the length is at most the chosen limit.

Try `gap = [1, 3, 5, 2]`. Cumulative addition gives `mark = [0, 1, 4, 9, 11]`. Each row of the original triangle now comes from one subtraction per entry.

| Span in gaps | Distances in source order |
|---:|---|
| 1 | 1, 3, 5, 2 |
| 2 | 4, 8, 7 |
| 3 | 9, 10 |
| 4 | 11 |

All 10 values differ, so `valid = 1`. A missing distance such as 6 is fine. For contrast, `[1, 2, 3, 4]` has distinct adjacent gaps but repeats distance 3 because 1 + 2 = 3. Its length is 10 and `valid = 0`.

The program stores each distance as a binary word. The general cell `allDistinct` saves writing 45 comparisons for five marks or 210 for seven. For five marks, the ten distances are five bits wide. The equation `unique = allDistinct(distances)` has the same effect as these two lines.

```text
USE check = allDistinct<10, 5>(distances)
unique = check.ok
```

The library checks each word against its predecessors. The first word passes automatically, so a two-mark ruler with only one distance works too.

### Change just the TOP line

For N ≥ 2 marks and a positive limit L, a safe choice is G = N − 1 and B = ceil(log₂(L + 1)). For seven marks and a limit of 25, write `TOP GolombRuler<7-1, clog2(25+1), 25>`. This gives five bits per gap. The historical four-bit setting below also captures every valid ruler for that specific case. Narrowing B in general can exclude solutions. For example, gaps `[1, 4]` fit a length limit of 5 but need three bits per gap.

| Selection | Marks | Input bits | Cases checked within the stated domain | Valid |
|---|---:|---:|---:|---:|
| `TOP GolombRuler<3, 2, 6>` | 4 | 6 | All 64 | 2 |
| `TOP GolombRuler<4, 3, 11>` | 5 | 12 | All 4,096 | 4 |
| `TOP GolombRuler<5, 3, 17>` | 6 | 15 | All 32,768 | 8 |
| `TOP GolombRuler<6, 4, 25>` | 7 | 24 | All 175,840 positive encodable sequences of length ≤ 25 | 10 |

The parameters are the gap count G, bits per gap B and inclusive length limit. They reproduce the active five-mark setting in LinearBoolean and the seven-mark setting in BLB. The bit budget restricts every gap to at most 2ᴮ − 1. The length limit must fit in the length word. These counts include reflected rulers separately. They describe the chosen domains and do not establish optimality.

For the five-mark file, a future request to find every input with `valid = 1` should return exactly these gap sequences, in any order.

```text
[1, 3, 5, 2]    [2, 5, 3, 1]
[2, 5, 1, 3]    [3, 1, 5, 2]
```

**Why widen the sum?** Six 4-bit gaps can add up to 90 even with a length limit of 25. Using the limit to size the accumulator could make long rulers wrap into the accepted range. The formula `B + clog2(G)` gives seven bits here because G × (2ᴮ − 1) is strictly less than 2 raised to that width. As a boundary check, six gaps of 15 give `length = 90` and `valid = 0`.

### Rebuild the original BLB triangle

[GolombRulerBLB.logic](examples/GolombRulerBLB.logic) follows the old C# `EBSolveOGR` network. The inputs are still binary gaps. Each triangle entry is now a bitmap in which **bit d − 1 means distance d**. The only output is `valid`, corresponding to BLB's `vSolution`. Ask for `"inputs":{"gap":"?"}` and `"require":{"valid":1}` in [a solve call](../Interface/LogicMCP.md). Use inspection paths to see inside the triangle.

**Watch the second parameter.** The bitmap version takes the maximum gap M and derives its input width with `clog2(M+1)`. Choose M = 2ᴮ − 1 to reproduce a B-bit BLB setting. This keeps the bitmap dimensions expressible using the existing static arithmetic. Positive G and M and a limit between 0 and G × M inclusive are supported.

| Marks | Binary TOP (G, B, Limit) | Bitmap TOP (G, M, Limit) | Assignments compared | Valid |
|---:|---|---|---:|---:|
| 4 | `GolombRuler<3,2,6>` | `GolombRulerBLB<3,3,6>` | 64 | 2 |
| 5 | `GolombRuler<4,3,11>` | `GolombRulerBLB<4,7,11>` | 4,096 | 4 |
| 6 | `GolombRuler<5,3,17>` | `GolombRulerBLB<5,7,17>` | 32,768 | 8 |
| 7 | `GolombRuler<6,4,25>` | `GolombRulerBLB<6,15,25>` | 16,777,216 | 10 |

The bitmap file defaults to BLB's seven-mark setting. Try `gap = [1,3,6,8,5,2]`. Below, each number gives the distance represented by the single set bit of that entry. The first column also gives the nonzero mark positions measured from the origin.

```text
level 0      1    3    6    8    5    2
level 1      4    9   14   13    7
level 2     10   17   19   15
level 3     18   22   21
level 4     23   24
level 5     25
```

1. `GapMap` implements BLB's `CreateBitMapOfE8Block`. For the fifth gap, binary `0101` sets `GolombRulerBLB.base[4].bits[4]`. Zero maps to no hits and fails the separate `positive` check. This check also excludes values above M when M uses only part of the binary range.
2. `MappedAplusB` extends each span by one gap. For a total of 7 the possible ordered pairs are (1,6), (2,5), (3,4), (4,3), (5,2) and (6,1). The last two gaps activate (5,2), setting `GolombRulerBLB.triangle[1][4][6]`. The addition in the indices happens at expansion time. There is no binary carry chain in this cell.
3. `columns[d-1]` gathers the d-th distance bit from every real entry in row order. Each of the 25 permitted distances may appear zero times or once. `AtMostOne` builds BLB's explicit alternatives for no hit and each possible sole hit. All higher columns must be empty. For this example the 21 distances are distinct, and 11, 12, 16 and 20 are unused.
4. Each bitmap uses G × M bits, the full range BLB examined inside its 8,192-slot container. Even a sum of 90 is visible at index 89. Truncating at 25 would hide forbidden distances. Unused positions in the rectangular triangle are driven to zero and excluded from the column tests.

To see a collision, switch to `TOP GolombRulerBLB<4,7,11>` and supply `[1,2,3,4]`. Distance 3 appears as the third gap and as the sum of the first two. The array `GolombRulerBLB.columns[2]` reads `[0,0,1,1,0,0,0,0,0,0]`. Consequently `allowed[2]` and `valid` both read 0.

## 4. Follow a fixed SHA-256 computation

[SHA256.logic](examples/SHA256.logic) evaluates the three ASCII bytes `abc`. It includes their padded block, the schedule, all 64 rounds and the final word additions from [FIPS 180-4](https://csrc.nist.gov/pubs/fips/180-4/upd1/final). This example has no free inputs. Padding arbitrary messages and processing multiple blocks are outside this fixture.

Read the outer cell first. `state[0]` holds eight initial words. Each `step[t]` reads one state and produces the next. The final loop adds corresponding words from states 0 and 64. This models 64 successive steps in an acyclic network.

Compare the following values with the [NIST one-block worked example](https://csrc.nist.gov/CSRC/media/Projects/Cryptographic-Standards-and-Guidelines/documents/examples/SHA256.pdf). The document's round t corresponds to `state[t+1]`.

| Inspection path | Expected hexadecimal value |
|---|---|
| `SHA256abc.schedule.w[0]` | `61626380` |
| `SHA256abc.schedule.w[15]` | `00000018` |
| `SHA256abc.state[1][0]` | `5d6aebcd` |
| `SHA256abc.state[64][0]` | `506e3058` |
| `SHA256abc.digest[0]` | `ba7816bf` |

Print digest words 0 through 7 as eight hex digits each, including leading zeros.

```text
ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad
```

## 5. Count ones and mismatched pairs

Luna's [PalCount](examples/PalCount.logic) uses two ways to pair bits. Each `Pop2` counts the ones in two adjacent positions. The sum `s[K]` gives the population count. The second loop compares opposite ends of the word and moves inward. Each mismatched mirror pair needs exactly one bit flip, so `d[K]` gives the minimum distance to a palindrome.

With `TOP PalCount<4>`, evaluate `in = 0b10000011`. The three ones give `count = 3`. The outer bits match, but the next pair differs, so `pal = 0` and `distance = 1`. Clearing bit 1 produces `0b10000001`, a palindrome. Leading zeros are part of the word.

Change the last line to `TOP PalCount<8>` for 16 bits. See the [README](../README.md#palcount) for the counting formula and a reverse query.

## 6. Diagnose a countdown display

A decimal digit counts down once per tick and wraps from 0 to 9. A single segment is permanently dark. The display reads **5**, then **5** again. Did the counter stop?

[Countdown](examples/Countdown.logic) uses one bit for each segment. The mask `0x6d` lights the five segments of a 5. The output `valid` restricts `start` to decimal digits and `dark` to exactly one bit. `seen` holds the three visible patterns. Select `Countdown.digit` to see the underlying counter.

| Observed pattern | Possible explanations |
|---|---|
| 5 | Four combinations of starting digit and dark segment |
| 5, 5 | Only a start of 6 with the lower-left segment dark (mask 16) |
| 5, 5, 5 | No solution under these assumptions |

The real digits are 6, 5, 4. The lower-left segment distinguishes 6 from 5 and is already off for 5 and 4. The next display will therefore read 4. Try the [complete call](../README.md#countdown) and vary the number of observations.

## Checks performed during drafting

A temporary grammar checker accepted the original five entries and the library against [Grammar.ebnf](Grammar.ebnf). A separate temporary evaluator read the example and library equations. The adder matched integer addition. WordOps matched direct bit placement in 6,144 cases across widths 1 through 6, both control bits and counts from 0 through 2W + 1. The library's `allDistinct` matched set-based uniqueness on all 21,844 arrays of one through seven two-bit words.

The ruler matched independent sums of consecutive gaps, including the full distance multiset and the reported length. For seven marks the check generated increasing mark positions through 25, filtered gaps to four bits, and also tried the overflow boundary above. All 64 eight-word states matched NIST and the final digest matched Python's `hashlib.sha256(b"abc")`.

For the BLB comparison, a temporary vector evaluator translated the two ruler examples and `allDistinct` into operations over batches of assignments. Their `valid` bits agreed for every assignment in the four rows above, including zero gaps and excessive lengths. Independent enumeration of increasing mark positions gave the same solution sets, including reflections. These checks compare the two LogicMCP descriptions. They do not run the historical C# symbolic expansion.

The checks above describe the original design work. The C# implementation also has [automated tests](../LogicMCP.Tests) and an [end-to-end MCP check](../LogicMCP.Tests/verify_stdio.py).
