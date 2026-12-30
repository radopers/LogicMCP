"""Package the Release outputs after Publish-Portable.ps1 and Publish-Linux.ps1.
Run on Windows with Python 3.10+. This script never uploads or publishes.
"""
from hashlib import sha256
from io import BytesIO
import json
import os
from pathlib import Path
import tarfile
import zipfile
from xml.etree import ElementTree

root = Path(__file__).resolve().parents[1]
build = root / "Portable/Release"
nuget = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages"))
version = ElementTree.parse(root / "Directory.Build.props").findtext(".//Version")
manifest = json.loads((root / "deploy/manifest.json").read_bytes())
if manifest["version"] != version:
    raise ValueError("Check the manifest and Directory.Build.props versions")
catalog = json.loads((root / "Interface/tools.json").read_bytes())
if {t["name"] for t in manifest["tools"]} != {t["name"] for t in catalog["tools"]}:
    raise ValueError("Bundle tool list differs from the server")
out = build / f"v{version}"
assets = out / "assets"
assets.mkdir(parents=True, exist_ok=True)


def notices(deps):
    items = {"LICENSE": (root / "LICENSE").read_bytes(),
             "licenses/Apache-2.0.txt": (root / "deploy/Apache-2.0.txt").read_bytes()}
    lines = ["LogicMCP and its source are distributed under the MIT license.",
             "The following bundled components retain their own licenses.", ""]
    libraries = json.loads(deps.read_bytes())["libraries"]
    if f"{deps.name.removesuffix('.deps.json')}/{version}" not in libraries:
        raise ValueError(f"Version mismatch in {deps}")
    for package in libraries:
        name, ver = package.split("/")
        if name.startswith("LogicMCP."):
            continue
        if name.startswith("runtimepack."):
            name = name.removeprefix("runtimepack.")
            folder = nuget / name.lower() / ver
            lines.append(f"{name} {ver} — see licenses/{name}/")
            files = [p for p in folder.iterdir() if p.name.upper() in
                     {"LICENSE", "LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"}]
            if not any(p.stem.upper() == "LICENSE" for p in files):
                raise FileNotFoundError(f"Missing runtime license in {folder}")
            for f in files:
                items[f"licenses/{name}/{f.name}"] = f.read_bytes()
        elif name.startswith("ModelContextProtocol"):
            lines.append(f"{name} {ver} — © Model Context Protocol a Series of LF Projects, LLC. Apache-2.0")
        elif name == "Microsoft.Extensions.AI.Abstractions":
            lines.append(f"{name} {ver} — © Microsoft Corporation. All rights reserved. MIT")
            mit = items["LICENSE"].decode()
            lines.append(mit[mit.index("Permission is hereby"):])
        else:
            raise ValueError(f"Review notices for {package}")
    items["THIRD-PARTY-NOTICES.txt"] = ("\n".join(lines) + "\n").encode()
    return items


def windows(app):
    name = f"LogicMCP.{app}"
    framework = "net10.0-windows" if app == "WinForms" else "net10.0"
    deps = root / name / "bin/Release" / framework / "win-x64" / (name + ".deps.json")
    exe = name + ".exe"
    return {exe: (build / name / exe).read_bytes(), **notices(deps)}


def file_mode(path):
    return 0o755 if Path(path).name in {"LogicMCP.Server", "createdump"} else 0o644


def archive(name, files):
    with zipfile.ZipFile(assets / name, "w") as z:
        for path, data in sorted(files.items()):
            info = zipfile.ZipInfo(path)
            info.create_system = 3  # Preserve POSIX permissions even when built on Windows.
            info.external_attr = (0o100000 | file_mode(path)) << 16
            z.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED)


def pack_linux():
    folder = build / "linux-x64"
    deps = folder / "LogicMCP.Server.deps.json"
    files = notices(deps)
    for f in folder.iterdir():
        if not f.is_file() or (f.suffix not in {".dll", ".so"} and f.name not in {
                "LogicMCP.Server", "createdump", deps.name, "LogicMCP.Server.runtimeconfig.json"}):
            raise ValueError(f"Unexpected publish file {f}")
        files[f.name] = f.read_bytes()
    if not files["LogicMCP.Server"].startswith(b"\x7fELF"):
        raise ValueError("Expected a Linux executable")
    with tarfile.open(assets / linux, "w:gz", compresslevel=6) as tar:
        for path, data in sorted(files.items()):
            info = tarfile.TarInfo(path)
            info.size = len(data)
            info.mode = file_mode(path)
            tar.addfile(info, BytesIO(data))
    return files


def pack_bundle(rid, files):
    # The Windows manifest supplies the shared identity, tool list and version.
    spec = manifest
    if rid == "linux-x64":
        spec = manifest | {
            "description": "Solve finite Boolean networks locally on glibc Linux x64. Start with logic_help.",
            "compatibility": {"platforms": ["linux"]},
            "server": {
                "type": "binary",
                "entry_point": "server/LogicMCP.Server",
                "mcp_config": {"command": "${__dirname}/server/LogicMCP.Server", "args": []}
            }
        }
    payload = {"manifest.json": (json.dumps(spec, indent=2) + "\n").encode()}
    for name, data in files.items():
        is_notice = name in {"LICENSE", "THIRD-PARTY-NOTICES.txt"} or name.startswith("licenses/")
        payload[name if is_notice else f"server/{name}"] = data
    target = spec["server"]["entry_point"]
    config = spec["server"]["mcp_config"]
    if target not in payload or config != {"command": "${__dirname}/" + target, "args": []}:
        raise ValueError(f"Invalid launch command for {rid}")
    name = f"LogicMCP-{rid}.mcpb"
    archive(name, payload)
    return name


workbench = "LogicMCP-Workbench-win-x64.zip"
server = "LogicMCP-Server-win-x64.zip"
linux = "LogicMCP-Server-linux-x64.tar.gz"
archive(workbench, windows("WinForms"))
files = windows("Server")
archive(server, files)
bundles = [pack_bundle("win-x64", files), pack_bundle("linux-x64", pack_linux())]
hashes = {name: sha256((assets / name).read_bytes()).hexdigest()
          for name in (*bundles, workbench, server, linux)}
(assets / "SHA256SUMS.txt").write_bytes("".join(f"{h}  {n}\n" for n, h in hashes.items()).encode())
metadata = {
    "$schema": "https://static.modelcontextprotocol.io/schemas/2025-12-11/server.schema.json",
    "name": "io.github.radopers/logicmcp",
    "title": manifest["display_name"],
    "description": "Solve finite Boolean networks locally on Windows or glibc Linux x64. Start with logic_help.",
    "version": version,
    "repository": {"url": manifest["repository"]["url"], "source": "github"},
    "websiteUrl": manifest["homepage"],
    "packages": [{
        "registryType": "mcpb",
        "identifier": f"{manifest['repository']['url']}/releases/download/v{version}/{bundle}",
        "fileSha256": hashes[bundle],
        "transport": {"type": "stdio"}
    } for bundle in bundles]
}
(out / "server.json").write_text(json.dumps(metadata, indent=2) + "\n", encoding="utf-8")
print(f"GitHub Release assets: {assets}\nRegistry metadata: {out / 'server.json'}")
