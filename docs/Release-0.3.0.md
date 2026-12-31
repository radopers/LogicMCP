LogicMCP 0.3.0 improves search on Windows and Linux x64. The six MCP tools and Boolean network language 0.2 remain compatible with existing calls.

### What changed

- **Four solver choices in the Windows workbench.** Brute force, Base, Base fast and Extended are available for one solution, existence checks and counts. Compare runs them sequentially and checks completed counts, verdicts and rows. Race runs Brute force and Extended together.
- **Automatic solver selection** considers the size and structure of the simplified problem. Base fast can use subset transforms for dense products. Extended keeps long parity expressions compact with exact arithmetic.
- **Vectorized enumeration** evaluates several 64-row blocks at a time on supported CPUs. The portable path remains available. On the test machine both seven-mark ruler models ran about 3.6× faster with vector batching. Both returned the same ten solutions.
- **A new comparison in the [interactive paper](https://radopers.github.io/LogicMCP/#timings)** shows when each method helps and when an engine reaches its expansion limit. See [measurements and reproduction steps](https://github.com/radopers/LogicMCP/blob/v0.3.0/LogicMCP.Benchmarks/Release-0.3.0.md).

### Choose one download

| File | Use |
|---|---|
| `LogicMCP-win-x64.mcpb` | Import into a compatible Windows x64 MCP client |
| `LogicMCP-linux-x64.mcpb` | Import into a compatible Linux x64 MCP client on a glibc system |
| `LogicMCP-Server-win-x64.zip` | Extract and point your client at `LogicMCP.Server.exe` |
| `LogicMCP-Server-linux-x64.tar.gz` | Extract and point your client at `LogicMCP.Server` |
| `LogicMCP-Workbench-win-x64.zip` | Open the desktop app, load PalCount, choose count and Compare, then press F5 |

The builds include the runtime and are unsigned. Check downloads against `SHA256SUMS.txt`. Standalone servers use stdio with no arguments. Reconnect the MCP client after upgrading.

[Setup and source](https://github.com/radopers/LogicMCP/tree/v0.3.0) · [MIT license](https://github.com/radopers/LogicMCP/blob/v0.3.0/LICENSE)
