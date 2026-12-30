"""Run the stdio contract against the native launch command of an unpacked MCPB."""
import json
import os
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[1]
folder = Path(sys.argv[1]).resolve()
manifest = json.loads((folder / "manifest.json").read_bytes())
base = json.loads((root / "deploy/manifest.json").read_bytes())
for key in ("name", "version", "tools", "repository"):
    assert manifest[key] == base[key]
assert manifest["compatibility"]["platforms"] == [sys.platform]
server = manifest["server"]
launch = server["mcp_config"]
assert "platform_overrides" not in launch and launch["args"] == []
exe = Path(launch["command"].replace("${__dirname}", str(folder))).resolve()
expected = {"win32": "LogicMCP.Server.exe", "linux": "LogicMCP.Server"}
assert exe == folder / "server" / expected[sys.platform] == folder / server["entry_point"]
assert not any((folder / "server" / name).exists() for os_id, name in expected.items() if os_id != sys.platform)
assert exe.is_file() and os.access(exe, os.X_OK), exe
subprocess.run([sys.executable, str(root / "LogicMCP.Tests/verify_stdio.py"), "--server", str(exe)], check=True)
