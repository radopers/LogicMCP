# Publish a local LogicMCP release

This guide covers `radopers/LogicMCP` version `0.3.0`. GitHub hosts the source, article and downloads. The MCP Registry entry points to separate Windows and glibc Linux x64 bundles. Users run the solver on their own machines. The optional [hosting guide](Hosting.md) is independent.

## 1. Upload the source

1. Sign in as `radopers` and open the existing [LogicMCP repository](https://github.com/radopers/LogicMCP).
2. Use **Add file → Upload files**. Open the prepared source folder in Explorer. Drag its **contents**, including the subfolders, onto GitHub. The top level should contain `README.md`, `LICENSE`, `server.json`, `LogicMCP.slnx` and `docs` directly. There should be no extra LogicMCP directory around them.
3. Check for `.github/workflows/build.yml`, `.gitignore` and `.gitattributes`. If the browser skips a dot file, use **Add file → Create new file**, enter its full relative name, paste the local text and commit. Keep the large downloads out of the source upload.
4. Commit to `main`. Check **Actions → Build and test** for the Windows and Ubuntu results, including both native bundle launch tests. The workflow runs tests only and makes no public release. For a release from these sources, wait for both to pass before publishing the corresponding binaries.

Suggested description

> Local Boolean solver for AI agents via MCP. Find solutions, count assignments and inspect circuits.

Optional topics include `mcp-server`, `model-context-protocol`, `boolean-logic`, `constraint-solving` and `csharp`.

[GitHub web upload instructions](https://docs.github.com/en/repositories/working-with-files/managing-files/adding-a-file-to-a-repository)

## 2. Enable the paper

Open **Settings → Pages**. Under **Build and deployment**, select **Deploy from a branch**, then **main**, **/docs** and **Save**. GitHub serves `docs/index.html` at [https://radopers.github.io/LogicMCP/](https://radopers.github.io/LogicMCP/). Open the paper link at the top of the README after the Pages deployment finishes. The download links will work once the release is public.

[GitHub Pages instructions](https://docs.github.com/en/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site)

## 3. Create the GitHub release

1. Open [New release](https://github.com/radopers/LogicMCP/releases/new). Select **Choose a tag**, enter `v0.3.0` including the v, and choose **Create new tag** on `main`.
2. Enter `LogicMCP 0.3.0` as the title. Paste the raw Markdown from [Release-0.3.0.md](Release-0.3.0.md) into the description.
3. Attach exactly these six files from the prepared `assets` directory. Keep the names and the bundle bytes unchanged.

| Release file | Purpose |
|---|---|
| `LogicMCP-win-x64.mcpb` | Windows x64 bundle for compatible local MCP clients |
| `LogicMCP-linux-x64.mcpb` | Linux x64 bundle for compatible local MCP clients on glibc systems |
| `LogicMCP-Server-win-x64.zip` | Windows server for clients configured by executable path |
| `LogicMCP-Workbench-win-x64.zip` | Desktop interface |
| `LogicMCP-Server-linux-x64.tar.gz` | Standalone Linux server |
| `SHA256SUMS.txt` | Verify the five downloads |

4. Review the tag, target, description and all six attachments. Publish the release when ready. GitHub provides the source archives automatically.
5. Download the [Windows bundle](https://github.com/radopers/LogicMCP/releases/download/v0.3.0/LogicMCP-win-x64.mcpb) and [Linux bundle](https://github.com/radopers/LogicMCP/releases/download/v0.3.0/LogicMCP-linux-x64.mcpb) in a private browser window. Keep the original filenames. From PowerShell in the source folder, check both downloads against the Registry metadata.

```powershell
$packages = (Get-Content -Raw .\server.json | ConvertFrom-Json).packages
if ($packages.Count -ne 2) { throw "Expected two MCP bundles" }
foreach ($package in $packages) {
    $name = [IO.Path]::GetFileName($package.identifier)
    $file = Join-Path $HOME "Downloads\$name"
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $package.fileSha256) {
        throw "Checksum mismatch for $name"
    }
    Write-Output "Verified $name"
}
```

Expect both filenames to pass. If a hash differs, check for an old download, a renamed file or a rebuilt bundle. Upload each [.mcpb file](https://github.com/modelcontextprotocol/mcpb) directly.

[GitHub release instructions](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)

## 4. Optional discovery through the official MCP Registry

The release works without registration. For an [MCPB listing](https://modelcontextprotocol.io/registry/package-types#mcpb-packages), the root [server.json](../server.json) identifies both GitHub assets by their individual URLs and SHA-256 checksums in the same `packages` array. The remote template in `deploy` is for a separately hosted service and is unused here.

1. Obtain the [official mcp-publisher CLI](https://modelcontextprotocol.io/registry/quickstart). For Windows x64, extract `mcp-publisher_windows_amd64.tar.gz` from the [publisher releases](https://github.com/modelcontextprotocol/registry/releases) to a tools directory outside the repository. Verify the downloaded archive against the published checksum. Use the full path to the executable if it is outside PATH.
2. Open PowerShell in the folder containing `server.json`. The installed publisher's validation command sends the listing metadata to the Registry for checking. It does not publish it. Wait until both GitHub assets are publicly downloadable.
3. Run each command separately. If validation reports an error, resolve it before continuing. Use the [GitHub device login](https://modelcontextprotocol.io/registry/authentication) with the account that owns `io.github.radopers/logicmcp`. Keep authentication codes private.

```powershell
mcp-publisher validate server.json
mcp-publisher login github
```

4. Check that the metadata shows version `0.3.0` and both bundle URLs. When ready to make the listing public, run

```powershell
mcp-publisher publish
mcp-publisher logout
```

5. Search the [MCP Registry](https://registry.modelcontextprotocol.io/) for `io.github.radopers/logicmcp`. A listing helps discovery. Each client or marketplace decides which listings and bundle types it supports.

## Rebuilding the release assets

Skip this section when using the prepared files. Rebuilding can change checksums. These commands need Windows x64, PowerShell 7, .NET SDK, Python 3.10+ and tar.

```powershell
.\Publish-Portable.ps1 -Configuration Release
.\Publish-Linux.ps1
python .\deploy\package_release.py
```

The packager reads the Release outputs and the runtime license notices in the NuGet build cache. Use only the six files under `Portable/Release/v0.3.0/assets` for this release. The neighboring `server.json` corresponds to that exact build. If rebuilding before publication, update the root metadata to match. The packager uses `deploy/manifest.json` for Windows and derives the Linux manifest with its own executable and platform. Unpack each bundle into a separate empty directory with `mcpb unpack`. Validate each extracted `manifest.json` with `mcpb validate` and run `python LogicMCP.Tests/verify_bundle.py <directory>` on its matching operating system.

Use a new version and tag for a changed public release. Update the application version, manifest, links, release notes and generated Registry file together. [Registry versions are immutable](https://modelcontextprotocol.io/registry/versioning).
