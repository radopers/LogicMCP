# LogicMCP tool interface · draft 0.1

For [network language 0.2](../Language/LogicMCP.md) · [Interactive examples](Workbench.html) · [Tool definitions](tools.json) · [22 request/result pairs](Examples.json) · [One stdio exchange](Exchange.jsonl)

**Interface contract.** A cell describes the circuit. A tool call describes one question about it. The model and the Windows Forms workbench use the same dispatcher. See the [application guide](../README.md) for startup, local transports, solver preferences and implementation limits. The HTML workbench remains a standalone illustration of the contract.

## Start here · find the five-mark rulers

For the shortest route call `logic_solve` with `{"network":{"example":"GolombRuler"},"inputs":{"gap":"?"},"require":{"valid":1},"mode":"all","select":["GolombRuler.mark","length"]}`.

For a reusable ID, give `logic_validate` the same network object or load [GolombRuler.logic](../Language/examples/GolombRuler.logic) as the complete text of `network.source`. Its last line selects `GolombRuler<4, 3, 11>`. Four gaps give five marks. Each gap has three bits. The limit is eleven. Validation returns the port shapes and an ID, here illustrated by `demo-ruler`.

```json
{
  "status": "complete",
  "networkId": "demo-ruler",
  "top": "GolombRuler",
  "inputs": {"gap": [4, 3]},
  "outputs": {"valid": [1], "length": [5]}
}
```

Send this call with the returned ID. A single question mark frees the entire array. The network already knows what a valid ruler is. Ask for the mark positions as well as the length.

```json
{
  "name": "logic_solve",
  "arguments": {
    "network": "demo-ruler",
    "inputs": {"gap": "?"},
    "require": {"valid": 1},
    "mode": "all",
    "select": ["length", "GolombRuler.mark"]
  }
}
```

```json
{
  "status": "complete",
  "mode": "all",
  "verdict": "sat",
  "count": "4",
  "rows": [
    {"inputs":{"gap":[1,3,5,2]}, "values":{"length":11,"GolombRuler.mark":[0,1,4,9,11]}},
    {"inputs":{"gap":[2,5,1,3]}, "values":{"length":11,"GolombRuler.mark":[0,2,7,8,11]}},
    {"inputs":{"gap":[2,5,3,1]}, "values":{"length":11,"GolombRuler.mark":[0,2,7,10,11]}},
    {"inputs":{"gap":[3,1,5,2]}, "values":{"length":11,"GolombRuler.mark":[0,3,4,9,11]}}
  ]
}
```

**Change only the question.** Set `"inputs":{"gap":[2,"?","?","?"]}` and the two middle rows remain. Set `"mode":"count"` and omit `select` to get their number without transferring rows. Keep mirrored rulers separate because their input assignments differ. With all four gaps free there are 4,096 candidate assignments. Fixing one gap leaves 512.

Asking for `valid = 1` and `length = 10` tests exactly length ten. To ask for **any** length up to ten, change the entry's last line to `TOP GolombRuler<4,4,10>`, validate again and require just `valid = 1`. Four bits cover every possible positive gap through ten. A completed negative answer to this second question plus an eleven-unit witness proves the minimum for five marks. The original three-bit setting alone restricts the domain.

## The six tools

Start with `logic_help` and empty arguments `{}`. The [quickstart](../Language/Quickstart.md) contains a working solve call. For a specific reference, pass `{"topic":"language"}`, `{"topic":"grammar"}`, `{"topic":"std"}` or `{"topic":"interface"}`. Use an example name such as `{"topic":"GolombRuler"}` and pass the returned `text` directly as `network.source`. The host already supplies std.logic.

The parameters below are the contents of `arguments`. The five network commands take `network` and optional `limits` on initial calls. The machine-readable [catalog](tools.json) gives the input and output JSON Schemas. This document supplies rules that depend on the network or the history of a page sequence.

| Tool | Other arguments | Success result |
|---|---|---|
| `logic_help` | Optional `topic` only, defaults to `quickstart` | `topic`, `uri` and `text` containing the requested guide or source |
| `logic_validate` | Requires complete source or a named example | `networkId`, `top`, `inputs`, `outputs` as resolved port shapes |
| `logic_evaluate` | Fixed `inputs`, optional `select` | `values` for one concrete assignment |
| `logic_solve` | `inputs`, `require`, `mode`, optional `select` and `pageSize` when applicable | A verdict and optionally rows or a count |
| `logic_truth_table` | `inputs`, optional `select`, `pageSize` | Every assignment of free bits with its observed values |
| `logic_analyze` | Nonempty `paths` | `dependsOn` maps each path to the TOP input bits it structurally depends on |

A continuation takes only `cursor` on the same tool. No separate commands are needed for loading, fetching pages, counterexamples or cancelling a running request. Solver choice is internal. A future backend must preserve the answers even if it simplifies the circuit differently.

### Pass the circuit once or inline

- For a self-contained call, use `"network":{"source":"TOP mux<8>\n"}`. The string contains the complete entry. Optional `libraries` is an ordered array of source strings without TOP. The host adds the 0.2 standard library exactly once. Source is data. The server never interprets it as a filesystem path, URL or host command.
- All network tools accept `"network":{"example":"GolombRuler"}`. The seven names are `FullAdder`, `WordOps`, `Countdown`, `GolombRuler`, `GolombRulerBLB`, `PalCount` and `SHA256`. Supply the name alone inside the object. To modify an example, get the full program from `logic_help` and use the source form instead. A TOP line alone can only select a CELL already in scope.
- For Luna's eight-bit palindrome detector, call `logic_solve` with `{"network":{"example":"PalCount"},"inputs":{"in":"?"},"require":{"count":4,"distance":2},"mode":"count"}`. The result's `count` is `"48"`, the number of matching words. The network's `count` output is the number of ones in each word.
- `logic_validate` takes source or a named example. Check the full 0.2 rules including expansion, shapes, drivers and bit cycles. A successful result returns an opaque immutable `networkId`. Any of the other four network tools can receive that string as `network`. They perform the same checks when given source directly. Calling validate first is optional.
- IDs belong to the issuing server instance and caller. They expire after 30 minutes of inactivity or a restart. Keep source locally for recovery. An expired or unrecognized ID gives `NETWORK_UNAVAILABLE`. Resubmit the source and replace the ID. There is no implicit current network, assignment or solver state. Changing a TOP parameter means submitting new source.
- A shape is a list of dimensions. The last is word width. A single bit is `[1]`. The shape `[4,3]` describes four three-bit values. A value such as `[1,3,5,2]` supplies those four words. Parameters, private wires and outputs never appear as settable inputs.

### Bind inputs explicitly

Supply **every** TOP input by its case-sensitive name once. An omitted port is an error. Use `{}` for a circuit with no inputs. Unknowns are independent per bit. Repeated uses of a particular bit in the network refer to the same variable.

| Entry in `inputs` | Meaning |
|---|---|
| `"A":7` or `"A":"0x7"` | Fixed unsigned word |
| `"Cin":0` | Fixed bit |
| `"A":"?"` | Every bit of A is free |
| `"A":"0b1?0?"` | Four-bit word, possible values 8, 9, 12 and 13 |
| `"gap":[2,"?","?","?"]` | First word fixed, other three free |
| `"gap":"?"` | Each element and bit of the array is free |

Use nonnegative exact JSON integers through 2⁵³ − 1 or unsigned `0x` / `0b` strings of any supported width. Reject booleans, nulls, duplicate JSON keys, unknown fields, overflowing values, ragged arrays and implicit array broadcast. Concrete literals are checked by value and zero-extended to the destination. A binary pattern containing a question mark must have exactly the destination width, leftmost bit most significant. A lone `"?"` can stand for any whole subarray. Only solve and truth table allow free inputs.

Results use JSON integers for word widths up to 53 bits. Wider words use lowercase `0x` hex padded to ⌈width/4⌉ digits. Arrays preserve order and nesting. Counts are always nonnegative decimal **strings** with no leading zeros except `"0"`. Never convert them through floating point.

### Separate the condition from the display

`require` is a nonempty map of TOP output names or their indexed elements or slices to concrete values. Every entry must hold simultaneously. Unmentioned outputs and bits are unconstrained. Use the same shape and fit rules as for fixed inputs. Reject overlapping requirements, even equal ones. To ask for a relation such as a comparison of two signals, expose a one-bit result in the network and require it to be 1. This keeps Boolean expressions in one language.

`select` controls observation only. Omission returns all TOP outputs under their short names. An empty list requests just the inputs in rows. Use a short TOP port name or a fully qualified language inspection path, including private wires and named child signals. Indices are decimal constants, slices are inclusive with the high bit first. No expressions or wildcards. Return values keyed exactly as requested. Duplicate paths, absent instances and invalid selectors are errors. Validation of paths happens before search, even if the result would be empty.

#### Only some output bits matter

Consider [Add<4>](../Language/examples/FullAdder.logic). Ask for the two middle sum bits to read `10`. The four-bit word is printed in the order 3, 2, 1, 0. The slice includes bit 2 and bit 1. Its value is binary `10`, which is decimal 2. Both outer bits and the carry are free to take whatever values the circuit produces.

```json
{
  "name":"logic_solve",
  "arguments":{
    "network":"demo-add",
    "inputs":{"A":"?","B":3,"Cin":0},
    "require":{"Sum[2:1]":2},
    "mode":"all"
  }
}
```

| A | Sum | Bit 3 | Required bits 2 and 1 | Bit 0 |
|---:|---:|---:|:---:|---:|
| 1 | 4 | 0 | **10** | 0 |
| 2 | 5 | 0 | **10** | 1 |
| 9 | 12 | 1 | **10** | 0 |
| 10 | 13 | 1 | **10** | 1 |

The equivalent condition is `"require":{"Sum[2]":1,"Sum[1]":0}`. Separate entries also handle nonadjacent bits. `"select":["Sum"]` would show the entire sum for each match. Selecting only `Sum[2:1]` would show 2 in every row and still return four assignments.

#### When a result needs a formula

For a range, OR, equality between two signals or another compound rule, calculate a flag in the source. An AI can add a small wrapper cell around an existing cell and choose the wrapper as TOP. Any reusable definitions supplied as a library omit their original TOP line.

```text
CELL Gauge(level[4], enabled) -> (ok) {
    ok = enabled & (level >= 5) & (level <= 9)
}
TOP Gauge
```

Set `"inputs":{"level":"?","enabled":1}` and `"require":{"ok":1}`. Exactly five levels pass. See `slice` and `condition` in [the examples](Examples.json). The same inputs with enabled fixed to 0 give no matches. There is no second expression parser in the MCP layer.

#### Inspect a signal

For example, `logic_evaluate` on [Add<4>](../Language/examples/FullAdder.logic) can inspect a carry halfway through the circuit.

```json
{
  "name":"logic_evaluate",
  "arguments":{
    "network":"demo-add",
    "inputs":{"A":7,"B":1,"Cin":0},
    "select":["Sum","Cout","Add.F[2].Cout","Add.carry"]
  }
}
```

The four values are 8, 0, 1 and 14. The private wire `carry[5]` is one five-bit word. Its bits from index zero upward are 0, 1, 1, 1, 0.

### Choose the result you need

| Solve mode | What finishes the job | Successful payload in addition to `status`, `mode`, `verdict` |
|---|---|---|
| `exists` | A verified witness or proof of absence | No rows |
| `one` | Any verified witness or proof of absence | `rows` with one entry or none |
| `count` | Exact number of distinct satisfying assignments established | `count` only |
| `all` | Every distinct satisfying assignment returned | This page's `rows` and cumulative `count` |

Only `one` and `all` accept `select`. Only `all` and truth table accept `pageSize`. Every row contains the **full concrete** `inputs`, including fixed ports, and the selected `values`. A row can be replayed directly with `logic_evaluate`. Verify every reported witness against the original circuit. An unconstrained, unused free bit doubles the count. An engine that simplifies it away must restore both assignments during enumeration. With no free bits there is one candidate, even for zero input ports.

For a counterexample, ask whether B = 0 guarantees no carry out. This call finds A = 15 and Cin = 1, which refutes that claim. Fixing Cin to 0 as well makes the claim hold for this four-bit circuit.

```json
{
  "name":"logic_solve",
  "arguments":{
    "network":"demo-add",
    "inputs":{"A":"?","B":0,"Cin":"?"},
    "require":{"Cout":1},
    "mode":"one"
  }
}
```

For a truth table leave the controls of [WordOps](../Language/examples/WordOps.logic) free and fix x to 9. The four combinations of `(right, wrap)` in order give y = 2, 3, 4, 12. The table includes every assignment, even if outputs repeat. It has no `require` or `verdict`.

For structural analysis, `"paths":["Sum[1]","Add.F[0].Cout"]` on Add<4> returns five input bits for the former and three for the latter. Use the language's structural dependency edges before optimization. For each path take the union over its selected bits. Return distinct input bits in declaration order, then ascending array indices and ascending bit index. Use short TOP names, omitting the bit index for one-bit words. A constant returns an empty list. Even `x & 0` structurally depends on x. Actual influence requires a separate logical test.

### Read answers safely

| `status` | Meaning |
|---|---|
| `complete` | The requested task is finished. For `one` this can be the first witness. For `all` this closes the full enumeration. |
| `partial` | Check `stoppedBy`. Keep verified rows. Only a returned `cursor` allows continuation. |
| `error` | The request could not be used or execution failed. Read `diagnostics`. No logical conclusion. |

Only solve gives a `verdict`. **`unsat` requires a complete proof of absence.** A verified solution gives `sat`. An unfinished search with no established answer gives `unknown`. A partial `all` page reports `sat` when its cumulative count is positive and `unknown` otherwise. Partial `count` deliberately returns `unknown` without a count. Partial `one` and `exists` also return `unknown`. A finished exact count of zero gives `unsat`. No result after a disconnect or cancellation means no new conclusion.

### Page through a large answer

Enumerate `all` and truth tables in ascending lexicographic order by TOP input declaration, then array index in source order, then unsigned word value. The last word varies fastest. Implementations may use any search strategy internally. A single witness may differ from the first enumerated row.

- Default `pageSize` is 50, range 1 through 1,000. Return only whole rows. Page counts include previous pages in this chain. The final count is exact. A partial count for enumeration is the number delivered so far.
- If the page fills before exhaustion is established, return `status:"partial"`, `stoppedBy:"page"` and an opaque `cursor`. An output byte ceiling can likewise yield a shorter page with `stoppedBy:"output"`. A final empty page is valid if exhaustion was established after the previous page filled.
- Send just `{"name":"logic_solve","arguments":{"cursor":"demo-next"}}` for the next solve page. Use the original tool for a table too. The token binds the caller, tool, immutable network, bindings, conditions, selection, budgets, page size and position. A token expires 30 minutes after issue or at restart. An active token retains the network it needs. Replaying it resumes at the same position. Never append a retried page twice.
- Reject a wrong, expired or unknown token with `CURSOR_UNAVAILABLE`. Restart the original query from the beginning with a fresh result grid. Never silently start over. A cursor is local to the issuing service. A saved portable call must contain source and initial arguments.
- A time, expansion or memory stop yields a terminal partial result without a cursor. Preserve completed rows and the cumulative count for enumeration. If even one row cannot fit, return a terminal output stop and suggest a smaller selection in the UI. Retry terminal partials as a fresh query. A caller wanting only a number should use `count` from the start.

The [example pair](Examples.json) named `page1` and `page2` returns two rows each. The first count is `"2"`, the second is `"4"`. Adding those counts would double-count the first page.

### Optional search statistics

Set `"stats":true` on the first `logic_solve` or `logic_truth_table` request. Each complete or partial response then includes `stats`. Omit it or use `false` for compact results. Continue with `cursor` alone. The cursor remembers the setting. Statistics cover just this call, while the enumeration count is cumulative.

| Field | Meaning |
|---|---|
| `timeLimitMs` | Effective time budget in milliseconds for the whole call after host caps |
| `compileMs` | Elapsed milliseconds loading and compiling the network, zero for a saved ID or cursor |
| `searchMs` | Elapsed milliseconds in the search, including row construction and witness checks, zero if search never began |
| `gateCount` | Number of entries in the compiled gate array before input binding, including input and constant nodes |
| `freeInputBits` | Number of unknown bits after binding, before simplification |
| `backend` | `Simplified` for a shortcut, `Algebraic` for algebraic search, `BitParallel` for direct enumeration, `Fallback` for enumeration after an algebraic attempt |

A resource limit may stop compilation or setup. The last three fields appear only when known. Timings exclude queueing and transport. Binding and search setup use some of the same budget, so the two timings need not sum to the time limit. When a search times out, look at `freeInputBits` before increasing the budget. Binding more inputs or changing the encoding may reduce the search space.

### Budgets and diagnostics

`limits` accepts positive integers `timeMs` and `memoryMiB`, defaulting to 10,000 and 256 per call. Apply the smaller of requested and configured host limits, including compilation. Host configuration must also bound source size, graph expansion, response bytes and retained IDs and cursors. Reserve enough space for a small diagnostic. Classify resource stops as `time`, `memory`, `expansion` or `output`. Never silently restrict a word width or free input domain. Non-enumerating tools return no incomplete values or network IDs.

Errors return a nonempty `diagnostics` array. Each item has a stable `code`, human-readable `message` and optional `hint`, JSON Pointer `pointer` relative to arguments, inspection `path`, `file`, `line` and `column`. Use one-based lines and Unicode scalar columns after newline normalization. File labels are `entry`, `libraries[0]`, … or `std.logic`. Include expected shape and actual value type where possible.

| Typical code | Recovery |
|---|---|
| `INVALID_NETWORK` | Fix the indicated source and validate again |
| `INVALID_ARGUMENT`, `MISSING_INPUT`, `SHAPE_MISMATCH`, `VALUE_RANGE`, `UNKNOWN_PATH` | Correct the named field, selector or port |
| `NETWORK_UNAVAILABLE`, `CURSOR_UNAVAILABLE` | Recreate the network or restart enumeration |
| `ENGINE_ERROR` | Discard the failed answer and report the failure |

## One service, two clients

**AI via MCP.** The server advertises all six tools through `tools/list`. A model supplies the tool name and arguments. The client handles metadata, request IDs, cancellation and transport. Results include `structuredContent`. For a successful help call the text block contains the readable guide or source. Other text blocks mirror the JSON result. The server sets `isError` for tool errors such as invalid networks. A valid negative answer or partial result is a normal tool result. Malformed protocol calls and unknown tools produce JSON-RPC errors. See the [MCP tools specification](https://modelcontextprotocol.io/specification/2026-07-28/server/tools).

[Exchange.jsonl](Exchange.jsonl) shows a request and its reply on separate lines for the 2026-07-28 [request metadata](https://modelcontextprotocol.io/specification/2026-07-28/basic) and [stdio transport](https://modelcontextprotocol.io/specification/2026-07-28/basic/transports). MCP's `resultType:"complete"` means this tool invocation has returned. The inner LogicMCP `status` can still be `partial`. Let the protocol adapter handle version differences. Reserve stdout for messages. Send logs to stderr.

**Windows Forms.** Use one shared command dispatcher taking a tool name, typed arguments and a cancellation token. Both the MCP adapter and the form call it. The form can also replay a pasted name/arguments pair. The [offline workbench](Workbench.html) illustrates the interaction using the reference cases.

1. Open entry and library text locally. Validate and populate a tree of ports with shapes. Changing any source invalidates the selected ID, prior rows and cursor.
2. Choose a tool and mode. Offer Fixed, Free and Binary pattern per input or element. Require explicit bindings. For outputs show independent **Must equal** and **Show** controls. Offer qualified paths for watches. Show the number of free bits and a symbolic 2ᵏ candidate count.
3. Preview the JSON call. Run off the UI thread. Disable conflicting edits during execution or discard stale replies. A Stop action cancels local work and marks the display cancelled. For remote calls follow [MCP cancellation](https://modelcontextprotocol.io/specification/2026-07-28/basic/patterns/cancellation). A cancelled call may have no reply.
4. Display status, verdict, cumulative count and stop reason above the rows. Enable Next only with a cursor. Selecting a row can populate Evaluate with the full input object. Show diagnostics next to the offending field or source line.
5. Copy a portable request by replacing any ID with its source bundle. Save results separately. Changes to arguments invalidate continuation. Never require an AI connection for local use.

**Scope.** Solver comparisons and races are local desktop options. MCP solving uses automatic selection. The [SHA-256 fixture](../Language/examples/SHA256.logic) is a closed forward check with `inputs:{}`. Its eight output words are shown in the `abc` case. It has no configurable message or unknown input.
