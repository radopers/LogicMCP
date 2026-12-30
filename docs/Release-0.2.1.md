LogicMCP 0.2.1 offers separate MCP Bundles for Windows x64 and Linux x64 with glibc. Each download contains only the runtime for that platform. The six tools and language version 0.2 remain compatible with existing calls.

### What changed

- **Countdown** diagnoses a faulty seven-segment display. Two readings of 5 reveal the actual digits and predict the next reading. Try the [example call](https://github.com/radopers/LogicMCP/tree/v0.2.1#countdown) or load it in the workbench.
- **Optional statistics** on `logic_solve` and `logic_truth_table` help explain slow searches. Add `"stats":true` to the initial request for per-page measurements. Defaults stay compact.
- **Error messages** now point to nested arguments such as `/limits/timeMs`, escape special characters in field names and suggest `#` for OR and `!` for NOT.

### Choose one download

| File | Use |
|---|---|
| `LogicMCP-win-x64.mcpb` | Import into a compatible Windows x64 MCP client |
| `LogicMCP-linux-x64.mcpb` | Import into a compatible Linux x64 MCP client on a glibc system |
| `LogicMCP-Server-win-x64.zip` | Extract and point your client at `LogicMCP.Server.exe` |
| `LogicMCP-Server-linux-x64.tar.gz` | Extract and point your client at `LogicMCP.Server` |
| `LogicMCP-Workbench-win-x64.zip` | Open the Windows desktop app, load Countdown and press F5 |

The builds include the runtime and are unsigned. Check your download against `SHA256SUMS.txt`. Standalone servers use stdio with no arguments. Reconnect your client and refresh the tool definitions after upgrading.

[Setup and source](https://github.com/radopers/LogicMCP/tree/v0.2.1) · [Interactive paper](https://radopers.github.io/LogicMCP/) · [MIT license](https://github.com/radopers/LogicMCP/blob/v0.2.1/LICENSE)
