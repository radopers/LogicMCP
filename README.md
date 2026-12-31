# LogicMCP

**[Read the interactive technical paper](https://radopers.github.io/LogicMCP/)** · [Download version 0.3.0](https://github.com/radopers/LogicMCP/releases/tag/v0.3.0) · [MIT license](LICENSE)

**AI authorship.** The AI assistant credited as **GPT-6.3 Astra** generated the LogicMCP code, tests and documentation, including the interactive paper. Roland Adorni initiated the project and developed the original [AlgebraicBoolean method](https://radopers.github.io/AlgebraicBoolean/AlgebraicBoolean.html). The local AI agent Luna designed the [PalCount example](#palcount).

LogicMCP lets an AI client or a Windows desktop user ask questions about Boolean networks. Describe a circuit, fix some inputs and leave others free. The same compiler and solvers can evaluate outputs, find all solutions, count them, inspect signal dependencies and generate truth tables.

For example, the bundled five-mark ruler has **four** solutions up to length 11, including reflections. Try the [first MCP call](#give-an-ai-access) or run the example in the desktop app. The server includes six tools, seven example networks and a [quickstart](Language/Quickstart.md).

## Try it locally

Choose one download from the [GitHub release](https://github.com/radopers/LogicMCP/releases/tag/v0.3.0). No cloud account, API key or hosted LogicMCP service is required. Review the source before running local software. These builds are unsigned.

| What you want to do | Download | First step |
|---|---|---|
| Import an MCP Bundle on Windows x64 | [Windows MCP Bundle](https://github.com/radopers/LogicMCP/releases/download/v0.3.0/LogicMCP-win-x64.mcpb) | Import the file into your client, review permissions and enable LogicMCP. |
| Import an MCP Bundle on Linux x64 with glibc | [Linux MCP Bundle](https://github.com/radopers/LogicMCP/releases/download/v0.3.0/LogicMCP-linux-x64.mcpb) | Import the file into your client, review permissions and enable LogicMCP. |
| Configure a server by path on Windows x64 | [Windows server](https://github.com/radopers/LogicMCP/releases/download/v0.3.0/LogicMCP-Server-win-x64.zip) | Extract and configure your client to launch `LogicMCP.Server.exe` with no arguments. |
| Configure a server by path on Linux x64 with glibc | [Linux server](https://github.com/radopers/LogicMCP/releases/download/v0.3.0/LogicMCP-Server-linux-x64.tar.gz) | Extract with `tar -xzf LogicMCP-Server-linux-x64.tar.gz` and configure the absolute path to `LogicMCP.Server` with no arguments. |
| Explore circuits by hand on Windows x64 | [Windows workbench](https://github.com/radopers/LogicMCP/releases/download/v0.3.0/LogicMCP-Workbench-win-x64.zip) | Extract, open `LogicMCP.WinForms.exe` and press F5. |

Choose the bundle for the operating system where your MCP client launches the server. If the client lacks bundle support or drops Linux executable permissions, use the matching standalone server. The graphical workbench runs on Windows only.

Try this prompt after enabling the tools.

> Call logic_help, then use logic_solve to find every five-mark Golomb ruler of length at most 11. Show the marks and check whether the search is complete.

The bundle and standalone server use standard I/O by default. The workbench also offers [local HTTP](#give-an-ai-access). See [optional remote hosting](docs/Hosting.md) for operating your own service.

## Project status

This is an experimental reference implementation. Researchers, developers and companies are welcome to fork it, adapt it and integrate it into their own systems under the [MIT license](LICENSE). Ongoing support and regular updates are not planned. The bundled runtimes will age, so anyone maintaining a deployment should rebuild from source with current security updates. Third-party components retain their own licenses.

The [paper](https://radopers.github.io/LogicMCP/) also works offline. Open `docs/index.html` from the source tree. Maintainers can follow the [publishing guide](docs/Publishing.md).

## Build from source on Windows

With PowerShell 7 and the .NET 10 SDK or a newer compatible SDK, run the following from the repository root on Windows.

```powershell
.\Publish-Portable.ps1 -Configuration Release
.\Portable\Release\LogicMCP.WinForms\LogicMCP.WinForms.exe
```

Each folder in `Portable/Release` named after a Windows application contains a standalone x64 EXE. Copy either EXE by itself. The runtime, MCP host, standard library, guides and examples are bundled. Windows needs writable user temporary storage to unpack native components at startup. Republish for runtime updates.

For development in Visual Studio, open [LogicMCP.slnx](LogicMCP.slnx). Choose **LogicMCP Desktop** in the launch dropdown or set **LogicMCP.WinForms** as the startup project. Run with Ctrl+F5. Choose Release when timing a network. The build needs the .NET desktop development workload and the .NET 10 targeting packs. The desktop and local HTTP host use the .NET 10 Desktop and ASP.NET Core shared runtimes.

The app opens the five-mark ruler. Inside the workbench press **F5**. You should see four rows, with marks starting at 0 and ending at 11. The source on the left is editable. Drag the dividers to change pane sizes.

1. In the **gap** row change **Free** to **Pattern**, enter `[2,"?","?","?"]` and run again. Two rows remain.
2. Double-click one result to evaluate that exact input. The port values become fixed. Use **+ Path** to observe `GolombRuler.distances`. Run again to see the distance triangle in row order.
3. Choose **FullAdder** and click **Load**. The example sets A to 7, B to 1 and Cin to 0. Inspect `Add.F[2].Cout` and the sum. Choose **Analyze** to see structural input dependencies.
4. Choose **GolombRulerBLB** and click **Load** for the original seven-mark bitmap formulation. It has 24 free bits. Run in Release with a sufficient time budget. The example uses 30 seconds. The expected result is 10 assignments including reflections.
5. Click **MCP call** to inspect the JSON. **Copy portable call** includes the source bundle so a second process can replay it. A pasted call runs directly from that tab. **From bindings** regenerates it from the form.

**F6** validates the entry and refreshes port shapes. **Libraries** loads additional cells without a TOP line. The standard library is always included. **Save as** stores the entry text. To preserve bindings and project libraries together, keep a copy of the portable call. **Save result** exports the current JSON response. The grid accumulates returned pages. The JSON response represents the most recent page.

## Give an AI access

Choose one transport per client. No service is installed.

- **Local HTTP** starts automatically with the workbench. Connect to `http://127.0.0.1:52742/mcp`. The header button stops or restarts the listener. Closing the form stops its listener. Use `LogicMCP.WinForms.exe --no-mcp` for offline startup. To serve HTTP without the form, use `LogicMCP.Server.exe --http`. Only one instance can listen on the port. If busy, the form remains usable and offers a retry. The default endpoint trusts local clients. Keep this mode private. Add `--port 52743` after `--http` to change ports.
- **Remote HTTPS** works with either Windows application and the headless Linux server. Enable it explicitly with a public HTTPS origin and private key file. Each client gets its own bearer token. Follow the [hosting guide](docs/Hosting.md) before opening any ports.
- **Standard I/O** works independently of HTTP. Have the client launch the standalone server executable with no arguments. The process reserves stdout for protocol traffic. Adjust the path below if you move it.

On Linux, run `dotnet run --project LogicMCP.Server -c Release --no-launch-profile -- --http` from source, or use the [self-contained build](docs/Hosting.md#build-the-linux-server). The headless project has no Windows Forms dependency.

Example for clients that accept an `mcpServers` object. Replace the example path with the actual location of your executable.

```json
{
  "mcpServers": {
    "LogicMCP": {
      "command": "C:/Tools/LogicMCP.Server.exe",
      "args": []
    }
  }
}
```

### A first prompt for a local model

> Call logic_help with {}. Run the first example it gives you. Tell me which value of b works and how you know the list is complete.

The first of the six [tools](Interface/tools.json), `logic_help`, returns readable text even in clients that cannot open MCP resources. Omit the topic for the [quickstart](Language/Quickstart.md). Use `{"topic":"language"}` for the language definition, `{"topic":"std"}` for the library already in scope, `grammar` for EBNF and `interface` for the command reference. With `{"topic":"GolombRuler"}` the response text can go straight into `network.source`. Other samples are `FullAdder`, `WordOps`, `GolombRulerBLB`, [`Countdown`](#countdown), [`PalCount`](#palcount) and `SHA256`.

The same eleven files are available as read-only MCP resources under `logicmcp://docs/`, `logicmcp://lib/` and `logicmcp://examples/`. The server does not read arbitrary client-specified file paths.

For a built-in example, skip copying source. The following call returns all five-mark rulers up to length 11 with their mark positions. To change the example, send its complete CELL and TOP text as `network.source`. Only the standard library is automatically in scope.

```json
{
  "name": "logic_solve",
  "arguments": {
    "network": {"example":"GolombRuler"},
    "inputs": {"gap":"?"},
    "require": {"valid":1},
    "mode":"all",
    "select":["GolombRuler.mark","length"]
  }
}
```

After upgrading the executable, reconnect the MCP client and refresh its tool definitions. Server 0.3.0 improves automatic solver selection and vectorized search. The six tools, [optional statistics](Interface/LogicMCP.md#optional-search-statistics) and language version 0.2 remain compatible.

A complete call to paste into the MCP call tab

```json
{
  "name": "logic_solve",
  "arguments": {
    "network": {"source":"TOP oneHot<4>"},
    "inputs": {"x":"?"},
    "require": {"ok":1},
    "mode":"all",
    "pageSize":2
  }
}
```

The first page contains x = 1 and 2. Click **Next page** to obtain 4 and 8. With a programmatic client, send the same tool name with only the returned cursor in `arguments`. The final cumulative count is `"4"`. An interrupted search never proves absence.

## Countdown

A seven-segment display shows **5** twice in a row while the counter ticks down. One segment is permanently dark. Which one, and what number will you see next?

An AI client designed [Countdown](Language/examples/Countdown.logic) while testing the 0.2.0 bundle using only the built-in help. Choose **Countdown**, click **Load** and press **F5**, or send this call.

```json
{
  "name": "logic_solve",
  "arguments": {
    "network": {"example": "Countdown"},
    "inputs": {"start": "?", "dark": "?"},
    "require": {"valid": 1, "seen[0]": "0x6d", "seen[1]": "0x6d"},
    "select": ["Countdown.digit", "seen"],
    "mode": "all",
    "stats": true
  }
}
```

The only match starts at 6 with the lower-left segment dark (`dark = 16`). The real digits are 6, 5, 4, so the next display reads **4**. Removing `seen[1]` leaves four possibilities. Adding `"seen[2]":"0x6d"` rules them all out.

The optional `stats` object reports 11 free input bits, the effective time limit, compilation and search times, gate count and backend. Use `"stats":true` on the initial solve or truth-table call. Each page reports its own statistics. An early stop can leave some fields unavailable.

## PalCount

Luna designed [PalCount.logic](Language/examples/PalCount.logic) during the first usability test with a local AI agent. It asks how close a binary word is to reading the same in both directions. Leading zeros count.

Choose **PalCount**, click **Load** and press **F5**. The workbench leaves the eight-bit input `in` free and requires `pal = 1`, so the first run lists all 16 palindromes. The default `TOP PalCount<4>` compares four mirror pairs. Change the last line to `TOP PalCount<8>` for a 16-bit word.

| Output | Meaning |
|---|---|
| `count` | Number of ones in the input word |
| `pal` | 1 when all mirror pairs match, otherwise 0 |
| `distance` | Minimum number of bit flips needed to make the word a palindrome, one per mismatched pair |

How many eight-bit words have exactly four ones and need exactly two flips? Paste this into the **MCP call** tab and press **F5**.

```json
{
  "name": "logic_solve",
  "arguments": {
    "network": {"example": "PalCount"},
    "inputs": {"in": "?"},
    "require": {"count": 4, "distance": 2},
    "mode": "count"
  }
}
```

The solver returns **48 matching words**. Change `mode` to `"all"` to inspect them. To edit the example through MCP, call `logic_help` with `{"topic":"PalCount"}` and send the modified program as `network.source`.

### Why 48?

For a word of $2K$ bits with $M$ ones and distance $D$, Luna derived

$$
N(2K,M,D) = \binom{K}{D}\binom{K-D}{(M-D)/2}2^D.
$$

Choose the $D$ mismatched pairs. Each contains one set bit and can be either `01` or `10`. Of the remaining pairs, choose $(M-D)/2$ to be `11`. The rest are `00`. The result is zero unless $0 \le D \le K$, $D \le M \le 2K-D$ and $M-D$ is even.

Here, six choices of mismatched pairs, two choices for the `11` pair and four orientations give $6 \times 2 \times 4 = 48$. Across all 256 inputs the counts for distances 0 through 4 are **16, 64, 96, 64, 16**.

## Source map

| Project | Start reading here | Responsibility |
|---|---|---|
| Language | [Parser.cs](LogicMCP.Language/Parser.cs), [NameChecks.cs](LogicMCP.Language/NameChecks.cs) | Tokens with source locations, syntax tree, scopes and calls |
| Core | [Compiler.cs](LogicMCP.Core/Compiler.cs), [Expressions.cs](LogicMCP.Core/Expressions.cs) | Static expansion, contextual widths, hierarchy and driver checks |
| Core | [Graph.cs](LogicMCP.Core/Graph.cs), [Network.cs](LogicMCP.Core/Network.cs) | Bit dependencies, structural cycles and inspection paths |
| Solvers | [Evaluation.cs](LogicMCP.Solvers/Evaluation.cs), [Search.cs](LogicMCP.Solvers/Search.cs) | Constant folding, gate sharing, 64 assignments per pass and ordered pages |
| Solvers | [Algebra.cs](LogicMCP.Solvers/Algebra.cs) | Exact integer polynomials, simplification, counting and witnesses |
| Commands | [Dispatcher.cs](LogicMCP.Commands/Dispatcher.cs), [Bindings.cs](LogicMCP.Commands/Bindings.cs), [Help.cs](LogicMCP.Commands/Help.cs) | Six shared commands, embedded reference, JSON values, limits and continuations |
| Hosting | [McpHost.cs](LogicMCP.Hosting/McpHost.cs), [Reference.cs](LogicMCP.Hosting/Reference.cs) | Official ModelContextProtocol SDK 2.2.0, tools and resources for both applications |
| Server | [Program.cs](LogicMCP.Server/Program.cs) | Cross-platform stdio, HTTP and HTTPS entry point |
| WinForms | [Workbench.cs](LogicMCP.WinForms/Workbench.cs), [Builder.cs](LogicMCP.WinForms/Builder.cs), [Execution.cs](LogicMCP.WinForms/Execution.cs) | Layout, form bindings, portable JSON and results. Controls are constructed in C# |
| Tests | [Compilation.cs](LogicMCP.Tests/Compilation.cs), [Commands.cs](LogicMCP.Tests/Commands.cs), [Regression.cs](LogicMCP.Tests/Regression.cs) | xUnit compiler, protocol and solver tests |

### How LogicMCP chooses a solver

MCP requests and the workbench’s **MCP call** tab use **Auto**. The request mode specifies the desired result. The solver choice stays local. Optional stats identify the backend family. In the Windows **Bindings** tab, select **Solve** with **one**, **exists** or **count** to choose an engine or compare all four. See the [benchmark report](LogicMCP.Benchmarks/Release-0.3.0.md) for measurements and reproduction steps.

The [interactive parity example](https://radopers.github.io/LogicMCP/#engine) shows why the number of free bits matters. For a count on the same 16-bit circuit, leaving all bits free starts with Algebraic. Fixing one bit leaves 15 free and selects Brute force. The [selection rule](LogicMCP.Solvers/Search.cs) runs after simplification, which can settle constant conditions directly.

The compiler first checks **all** bit dependencies, including unused wires. Per-query optimization happens later. Inspection therefore preserves structural dependencies even if a constant would let the evaluator eliminate a gate.

- **Brute force** evaluates 64 assignments per word. On supported CPUs, it evaluates several adjacent words per vector and skips gates unrelated to the target. Before emitting a row it evaluates the full block so that probes and selected values are available. All-solutions and truth-table requests use enumeration for stable order.
- **Base** uses only positive literals. It multiplies each pair of terms directly, taking the union of their variable sets and adding the product of their integer coefficients.
- **Base fast** uses the same representation. It switches to subset zeta and Möbius transforms for sufficiently dense products involving at most 16 distinct variables. Sparse products still use direct multiplication.
- **Extended** (called `Algebraic` in timings) uses disjoint masks for A, !A and xA = 2A − 1. It cancels contradictory factors, combines signs, and uses exact shared powers of two as denominators to compress parity. Every algebraic witness is checked by forward evaluation.
- **Auto** enumerates below 16 free bits. From 16 bits it can use Extended for parity or Base fast for a small set of active inputs. Other mixed circuits generally switch to Extended at 20 bits. For a single witness it can first test the initial 64 assignments. If Extended grows too large, Auto can still enumerate within the remaining budget. Forced algebraic engines return a partial stop on expansion.
- **Race** runs Brute force and Extended concurrently and cancels outstanding work on a conclusive result. **Compare** runs all four sequentially and checks completed verdicts, counts and rows. Each engine has its own full budget. Elapsed times include setup. Hover over the summary for the full timing line.

### Practical limits

The language has no fixed-size unknown mask. Individual jobs are bounded. Defaults are 10 seconds and 256 MiB per worker. Host ceilings include 300 seconds, 1,024 MiB, 1,000,000 source characters, 128 project libraries, 48 shape dimensions, approximately two million gates and 1 MiB of structured result per page. Allocation checks conservatively count managed allocations on the executing worker. They are cooperative safeguards, not operating-system memory isolation. Extended caps each polynomial at 32,768 terms, checks a 300,000-unit work budget and retains a 16 MiB allocation guard. The Base variants cap each polynomial at 131,072 terms. An intractable query can still time out.

Network IDs expire after 30 idle minutes. Cursors expire 30 minutes after issue. Both disappear on restart. Remote handles belong to the issuing client key. Local HTTP clients share a trusted workspace, so treat the handles as private. The two in-memory stores are separately bounded. A fresh portable call recovers an expired query. Results are exact within the declared input widths. `partial` is never sufficient to infer that no solution exists.

## Rebuild and verify

For single-file builds, run [Publish-Portable.ps1](Publish-Portable.ps1) from this directory in Developer PowerShell. It defaults to Debug. The Visual Studio publish profile for each executable is named **Portable**. An ordinary IDE build still keeps its files separate for development.

```powershell
.\Publish-Portable.ps1
.\Publish-Portable.ps1 -Configuration Release
```

The script verifies that each application directory in `Portable\Debug` or `Portable\Release` contains exactly one EXE. To build the solution and verify the Debug version, run

```powershell
dotnet restore LogicMCP.slnx
dotnet build LogicMCP.slnx -c Debug --no-restore
dotnet test LogicMCP.Tests/LogicMCP.Tests.csproj -c Debug --no-build
Start-Process .\Portable\Debug\LogicMCP.WinForms\LogicMCP.WinForms.exe -ArgumentList --self-test -WindowStyle Hidden -Wait -PassThru
```

The last command runs a hidden Windows Forms smoke test and exits. For the optional protocol check, use Python with jsonschema 4 and run `python LogicMCP.Tests/verify_stdio.py --server Portable/Debug/LogicMCP.Server/LogicMCP.Server.exe --rulers`. This launches the standalone server, runs the quickstart, checks all help topics and reference calls and compares both seven-mark solution sets. Omit `--rulers` for a quick check.

Run `python LogicMCP.Tests/verify_http.py --server Portable/Release/LogicMCP.Server/LogicMCP.Server.exe` to check loopback access, proxy mode, concurrent clients and handle isolation. Add `--openssl openssl` with OpenSSL on PATH to test certificate-verified HTTPS on loopback.

See the [language](Language/LogicMCP.md), [worked examples](Language/Examples.md), [interface](Interface/LogicMCP.md) and [reference calls](Interface/Examples.json). The docs and examples here are project-local copies. Rebuild after changing embedded library, example or tool files.
