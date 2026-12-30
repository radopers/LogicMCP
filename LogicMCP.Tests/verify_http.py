"""Exercise a real server over loopback. Pass --openssl PATH to also verify direct TLS."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
import http.client
import json
import os
from pathlib import Path
import secrets
import socket
import ssl
import subprocess
import tempfile
import time

parser = argparse.ArgumentParser()
parser.add_argument("--server", type=Path, required=True)
parser.add_argument("--openssl")
args = parser.parse_args()
binary = str(args.server.resolve())
command = ["dotnet", binary] if binary.endswith(".dll") else [binary]
key_a, key_b = secrets.token_hex(32), secrets.token_hex(32)


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


@contextmanager
def serve(port, *options, password=""):
    proc = subprocess.Popen(command + ["--http", *options],
                            env={**os.environ, "LOGICMCP_PFX_PASSWORD": password})
    try:
        for _ in range(200):
            assert proc.poll() is None, "Listener exited during startup"
            try:
                socket.create_connection(("127.0.0.1", port), timeout=1).close()
                break
            except OSError:
                time.sleep(.05)
        else:
            raise TimeoutError("Listener did not start")
        yield
    finally:
        proc.terminate()
        proc.wait(10)


def rpc(port, host, key=None, method="tools/list", params=None, *, status=200, origin=None, tls=None):
    headers = {"Accept": "application/json, text/event-stream", "Content-Type": "application/json",
               "Host": host, "MCP-Protocol-Version": "2025-11-25"}
    if key:
        headers["Authorization"] = "Bearer " + key
    if origin:
        headers["Origin"] = origin
    message = json.dumps({"jsonrpc": "2.0", "id": 1, "method": method, "params": params or {}})
    conn = (http.client.HTTPSConnection("127.0.0.1", port, timeout=15, context=tls) if tls
            else http.client.HTTPConnection("127.0.0.1", port, timeout=15))
    try:
        conn.request("POST", "/mcp", message, headers)
        response = conn.getresponse()
        body = response.read().decode()
        assert response.status == status, (response.status, body[:200])
        if status != 200:
            return
        if response.getheader("Content-Type", "").startswith("text/event-stream"):
            body = next(line[5:] for line in body.splitlines() if line.startswith("data:") and "jsonrpc" in line)
        data = json.loads(body)
        assert "result" in data, data
        return data["result"]
    finally:
        conn.close()


def verify(folder):
    keys = folder / "clients.keys"
    keys.write_text(f"{key_a}\n{key_b}\n")
    host = "logic.example.org"
    proxy = ["--public-url", "https://" + host, "--keys", str(keys)]
    for bad in [["--listen", "0.0.0.0"], [*proxy, "--listen", "0.0.0.0"],
                ["--public-url", "http://" + host, "--keys", str(keys)],
                ["--public-url", "https://" + host], ["--port", "0"]]:
        failed = subprocess.run(command + ["--http", *bad], capture_output=True, timeout=10)
        assert failed.returncode != 0 and failed.stderr, bad

    port = free_port()
    with serve(port, "--port", str(port)):
        local = f"127.0.0.1:{port}"
        assert len(rpc(port, local, origin="http://" + local)["tools"]) == 6
        rpc(port, host, status=403)
        rpc(port, local, origin="https://" + host, status=403)
    print("Local listener and invalid configurations passed.")

    port = free_port()
    with serve(port, *proxy, "--port", str(port)):
        rpc(port, host, status=401)
        rpc(port, host, secrets.token_hex(32), status=401)
        rpc(port, "localhost", key_a, status=403)
        rpc(port, host, key_a, status=403, origin="https://other.example.org")
        init = rpc(port, host, key_a, "initialize", {"protocolVersion": "2025-11-25",
                   "capabilities": {}, "clientInfo": {"name": "test", "version": "1"}})
        assert init["serverInfo"]["name"] == "LogicMCP"
        assert len(rpc(port, host, key_a, origin="https://" + host)["tools"]) == 6

        def call(key, tool, **arguments):
            return rpc(port, host, key, "tools/call",
                       {"name": tool, "arguments": arguments})["structuredContent"]

        def solve(key):
            ident = call(key, "logic_validate", network={"source": "TOP oneHot<4>"})["networkId"]
            page = call(key, "logic_solve", network=ident, inputs={"x": "?"}, require={"ok": 1},
                        mode="all", pageSize=2, stats=True, limits={"timeMs": 60000})
            assert page["stats"]["timeLimitMs"] == 30000 and page["stats"]["compileMs"] == 0
            return ident, page["cursor"]

        with ThreadPoolExecutor(2) as pool:
            a, b = pool.map(solve, [key_a, key_b])
        assert a != b
        assert call(key_b, "logic_analyze", network=a[0])["diagnostics"][0]["code"] == "NETWORK_UNAVAILABLE"
        assert call(key_a, "logic_solve", cursor=b[1])["diagnostics"][0]["code"] == "CURSOR_UNAVAILABLE"
        for key, (_, cursor) in [(key_a, a), (key_b, b)]:
            assert call(key, "logic_solve", cursor=cursor)["count"] == "4"
        for _ in range(56):
            rpc(port, host, key_b, "ping")
        rpc(port, host, key_b, "ping", status=429)
        rpc(port, host, key_a, "ping")
    print("Proxy mode, parallel clients, private handles and per-key throttling passed.")

    if args.openssl:
        cert, private, pfx = (str(folder / name) for name in ("cert.pem", "key.pem", "test.pfx"))
        subprocess.run([args.openssl, "req", "-x509", "-newkey", "rsa:2048", "-nodes",
                        "-keyout", private, "-out", cert, "-days", "1", "-subj", "/CN=localhost",
                        "-addext", "subjectAltName=IP:127.0.0.1"], check=True, stderr=subprocess.PIPE)
        subprocess.run([args.openssl, "pkcs12", "-export", "-out", pfx, "-inkey", private,
                        "-in", cert, "-passout", "pass:temporary"], check=True)
        port = free_port()
        host = f"127.0.0.1:{port}"
        with serve(port, "--public-url", "https://" + host, "--keys", str(keys), "--listen",
                   "127.0.0.1", "--pfx", pfx, password="temporary"):
            tls = ssl.create_default_context(cafile=cert)
            rpc(port, host, status=401, tls=tls)
            assert len(rpc(port, host, key_a, tls=tls)["tools"]) == 6
        print("Direct HTTPS with certificate verification passed.")


with tempfile.TemporaryDirectory() as temp:
    verify(Path(temp))
