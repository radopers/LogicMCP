# LogicMCP 0.2 in one minute

Use the MCP tools directly. No files, shell commands or HTTP requests are needed. If your client already selected the tool, send only the object inside `arguments`.

## Solve a circuit you write

```json
{
  "name": "logic_solve",
  "arguments": {
    "network": {"source": "CELL Pair(a, b) -> (different) {\n    different = a ^ b\n}\nTOP Pair\n"},
    "inputs": {"a": 1, "b": "?"},
    "require": {"different": 1},
    "mode": "all"
  }
}
```

Expect one row with a = 1 and b = 0. The result is complete when `status` is `complete`. A partial search cannot prove absence. To continue a page, call the same tool with just `{"cursor":"the returned cursor"}`.

## Run a bundled example by name

Find every five-mark Golomb ruler of length at most 11. The four gaps are free. Require `valid` to be 1 and read the mark positions from each row's `values["GolombRuler.mark"]`.

```json
{
  "name": "logic_solve",
  "arguments": {
    "network": {"example": "GolombRuler"},
    "inputs": {"gap": "?"},
    "require": {"valid": 1},
    "mode": "all",
    "select": ["GolombRuler.mark", "length"]
  }
}
```

Use `network.example` for an unchanged example. To change its parameters, get its source from `logic_help` with `{"topic":"GolombRuler"}`, edit the TOP line and send the entire program in `network.source`. The TOP line alone needs a CELL definition. Only the standard library is already in scope.

## Write a network

- Use one equation per line. Put the opening brace on the CELL header line, the closing brace on its own line, and one TOP declaration last. Names are case sensitive.
- Plain ports are bits. `x[8]` declares one eight-bit unsigned word. `gap[4][3]` declares four three-bit words. Bit 0 is least significant.
- Use `!` for NOT, `&` for AND, `#` for OR, `^` for XOR, `==` for equality and `//` for comments. Each destination bit needs one driver.
- The standard library already supplies `mux(sel,a,b)`, `oneHot(x)` and `allDistinct(words)`. Never paste the library into the entry. Even `TOP oneHot<4>` alone is valid source.

## Choose a tool

- `logic_validate` takes `{"network":{"source":"TOP oneHot<4>"}}` and returns port shapes and a networkId. Other tools accept source directly or the returned ID as the value of `network`.
- `logic_evaluate` needs fixed `inputs` for every TOP input. Use `{}` for no inputs.
- `logic_solve` needs `inputs`, `require` and a mode of `one`, `all`, `exists` or `count`. Supply every input explicitly. A number fixes it, `"?"` leaves it free, and `"0b1?0?"` fixes part of a four-bit word. Arrays can mix numbers and question marks.
- `logic_truth_table` varies the free inputs. Omit `require` and `mode`.
- `logic_analyze` traces dependencies. Supply `paths`, for example `["different"]`, instead of inputs.

Use `require` to constrain outputs and `select` to choose what a row shows. If an argument check fails, compare the actual fields with a working call. If the same call fails again, report the error and arguments to the user.

Try Luna's eight-bit palindrome detector with `logic_solve`. Send `{"network":{"example":"PalCount"},"inputs":{"in":"?"},"require":{"pal":1},"mode":"all"}` to see all 16 palindromes. For each input, `count` gives its number of ones and `distance` gives the fewest bit flips needed to make it a palindrome.

To diagnose a faulty display, call `logic_solve` with `{"network":{"example":"Countdown"},"inputs":{"start":"?","dark":"?"},"require":{"valid":1,"seen[0]":"0x6d","seen[1]":"0x6d"},"mode":"all","select":["Countdown.digit","seen"]}`. Two readings of 5 reveal a real countdown of 6, 5, 4 with the lower-left segment dark.

Add `"stats":true` to an initial solve or truth-table call to see per-page timings, the effective time limit and how many input bits remain free after binding. A cursor remembers this option.

For more detail call `logic_help` with one topic. Use `language` for the full language, `std` for library source, `grammar` for EBNF, `interface` for tool arguments or an example name such as `PalCount` for ready-to-use source.
