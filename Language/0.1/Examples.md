# Reading the LogicMCP examples

These files are inputs for the future parser. They use [draft 0.1](LogicMCP.md). Each stands alone. Open the source alongside this walkthrough.

| Source | Code lines | What one short description builds |
|---|---:|---|
| [FullAdder.logic](examples/FullAdder.logic) | 15 | Four connected one-bit cells with two outputs each |
| [GolombRuler.logic](examples/GolombRuler.logic) | 14 | A configurable ruler with 10 distances for five marks or 21 for seven |
| [SHA256.logic](examples/SHA256.logic) | 64 | A fixed forward test with a schedule, 64 round instances and eight digest words |

Counts exclude comments and blank lines. Sixteen lines of the SHA-256 file are the round constants alone. The three examples use cells, static loops and array comprehensions. None needs text substitution or a problem-specific language keyword.

## 1. Follow a carry

In [FullAdder.logic](examples/FullAdder.logic), read `USE F[i]` as making one copy for each bit. With `TOP Add<4>`, the last copy reads `A[3]`, `B[3]` and `carry[3]`. It drives `Sum[3]` and the final carry. Replace the 4 with 32 to build a 32-bit adder.

| A | B | Cin | Sum | Cout |
|---:|---:|---:|---:|---:|
| 7 | 1 | 0 | 8 | 0 |
| 15 | 0 | 1 | 0 | 1 |
| 15 | 15 | 1 | 15 | 1 |

For all 512 inputs the check is `Sum + 16 × Cout = A + B + Cin` in ordinary integer arithmetic.

## 2. Read the distance triangle

[GolombRuler.logic](examples/GolombRuler.logic) uses the adjacent gaps from the old LinearBoolean and BLB programs. The first mark is always at 0. The network reports the actual length even for invalid input. It accepts a ruler when every gap is positive, every distance is unique and the length is at most the chosen limit.

Try `gap = [1, 3, 5, 2]`. Cumulative addition gives `mark = [0, 1, 4, 9, 11]`. Each row of the original triangle now comes from one subtraction per entry.

| Span in gaps | Distances in source order |
|---:|---|
| 1 | 1, 3, 5, 2 |
| 2 | 4, 8, 7 |
| 3 | 9, 10 |
| 4 | 11 |

All 10 values differ, so `valid = 1`. A missing distance such as 6 is fine. For contrast, `[1, 2, 3, 4]` has distinct adjacent gaps but repeats distance 3 because 1 + 2 = 3. Its length is 10 and `valid = 0`.

The program stores each distance as a binary word. The legacy one-hot representation can remain an implementation choice. The general operation `allDistinct` saves writing 45 comparisons for five marks or 210 for seven. A compiler can expand the five-mark instance to the following equivalent expression.

```text
unique = all([distances[p] != distances[q]
              FOR p IN 0..8 FOR q IN p+1..9])
```

### Change just the TOP line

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

## 3. Follow a fixed SHA-256 computation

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

## Checks performed during drafting

A temporary grammar checker accepted all three files against [Grammar.ebnf](Grammar.ebnf). A separate temporary evaluator read the example equations and generated instances. The adder matched integer addition. The ruler matched independent sums of consecutive gaps, including the full distance multiset and the reported length. For seven marks the check generated increasing mark positions through 25, filtered gaps to four bits, and also tried the overflow boundary above. All 64 eight-word states matched NIST and the final digest matched Python's `hashlib.sha256(b"abc")`.

These are test cases for the future compiler. The temporary checks covered the constructs exercised here. They do not certify every language rule or measure the speed of any solver.
