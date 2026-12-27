"""End-to-end check with jsonschema 4. Use --server FILE to test a standalone EXE."""
import argparse
import json
from pathlib import Path
import subprocess
from jsonschema import Draft202012Validator

root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--server", type=Path, default=root / "LogicMCP.Server/bin/Debug/net10.0/LogicMCP.Server.dll")
parser.add_argument("--rulers", action="store_true")
options = parser.parse_args()
server = options.server.resolve()
command = ["dotnet", str(server)] if server.suffix == ".dll" else [str(server)]
child = subprocess.Popen(command, cwd=server.parent, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                         text=True, encoding="utf-8")
sequence = 0


def send(message):
    child.stdin.write(json.dumps({"jsonrpc": "2.0", **message}) + "\n")
    child.stdin.flush()


def rpc(method, params):
    global sequence
    sequence += 1
    send({"method": method, "params": params, "id": sequence})
    while True:
        data = json.loads(child.stdout.readline())
        if data.get("id") == sequence:
            assert "error" not in data, data
            return data["result"]


def main():
    info = rpc("initialize", {"protocolVersion": "2025-11-25", "capabilities": {},
                             "clientInfo": {"name": "ContractTest", "version": "1.0"}})
    assert info["serverInfo"]["name"] == "LogicMCP"
    send({"method": "notifications/initialized"})
    tools = {t["name"]: t for t in rpc("tools/list", {})["tools"]}
    expected_tools = json.loads((root / "Interface/tools.json").read_text(encoding="utf8"))["tools"]
    for tool in expected_tools:
        for prop in ["description", "inputSchema", "outputSchema"]:
            assert tools[tool["name"]][prop] == tool[prop], (tool["name"], prop)
    resources = rpc("resources/list", {})["resources"]
    topics = tools["logic_help"]["inputSchema"]["properties"]["topic"]["enum"]
    samples = {path.stem for path in (root / "Language/examples").glob("*.logic")}
    assert len(resources) == len(topics) == len(samples) + 5
    assert samples <= set(topics)
    for name, tool in tools.items():
        if name != "logic_help":
            choices = tool["inputSchema"]["properties"]["network"]["oneOf"]
            listed = next(c["properties"]["example"]["enum"] for c in choices if "example" in c.get("properties", {}))
            assert set(listed) == samples, name
    texts = {}
    for resource in resources:
        texts[resource["uri"]] = rpc("resources/read", {"uri": resource["uri"]})["contents"][0]["text"]
    for topic in topics:
        params = {} if topic == "quickstart" else {"topic": topic}
        result = rpc("tools/call", {"name": "logic_help", "arguments": params})
        body = result["structuredContent"]
        Draft202012Validator(tools["logic_help"]["outputSchema"]).validate(body)
        assert body["topic"] == topic
        assert body["text"] == result["content"][0]["text"] == texts[body["uri"]]
        if topic == "quickstart":
            calls = [json.loads(chunk.split("```")[0]) for chunk in body["text"].split("```json")[1:]]
            call, ruler = calls
            for sample in calls:
                Draft202012Validator(tools[sample["name"]]["inputSchema"]).validate(sample["arguments"])
            answer = rpc("tools/call", call)["structuredContent"]
            assert answer["status"] == "complete" and answer["count"] == "1"
            assert answer["rows"][0]["inputs"] == {"a": 1, "b": 0}
            named = rpc("tools/call", ruler)["structuredContent"]
            assert named["status"] == "complete" and named["count"] == "4"
            args = ruler["arguments"] | {"network": {"source": "TOP GolombRuler<4, 3, 11>"}}
            error = rpc("tools/call", {"name": "logic_solve", "arguments": args})
            diagnostic = error["structuredContent"]["diagnostics"][0]
            assert error["isError"] and diagnostic["code"] == "INVALID_NETWORK"
            assert '"example":"GolombRuler"' in diagnostic["hint"]
        elif topic == "std":
            assert body["text"].splitlines() == (root / "Language/lib/std.logic").read_text().splitlines()
        elif "/examples/" in body["uri"]:
            assert body["text"].splitlines() == (root / "Language/examples" / f"{topic}.logic").read_text(encoding="utf8").splitlines()
            check = rpc("tools/call", {"name": "logic_validate", "arguments": {"network": {"source": body["text"]}}})
            assert check["structuredContent"]["status"] == "complete"
            args = {"network": {"example": topic}}
            Draft202012Validator(tools["logic_validate"]["inputSchema"]).validate(args)
            by_name = rpc("tools/call", {"name": "logic_validate", "arguments": args})["structuredContent"]
            for field in ["status", "top", "inputs", "outputs"]:
                assert by_name[field] == check["structuredContent"][field]
    # Exercise the published PalCount request exactly as a reader can paste it.
    readme = (root / "README.md").read_text(encoding="utf8")
    sample = json.loads(readme.split("## PalCount")[1].split("```json")[1].split("```")[0])
    Draft202012Validator(tools[sample["name"]]["inputSchema"]).validate(sample["arguments"])
    result = rpc("tools/call", sample)["structuredContent"]
    assert result["status"] == "complete" and result["count"] == "48"
    bad = rpc("tools/call", {"name": "logic_help", "arguments": {"topic": "../file"}})
    assert bad["isError"] and bad["structuredContent"]["status"] == "error"
    examples = json.loads((root / "Interface/Examples.json").read_text(encoding="utf8"))
    assert named == next(case["expected"] for case in examples if case["id"] == "rulers")
    handles = {}
    for case in examples:
        call = case["call"]
        args = call["arguments"]
        for key in ["network", "cursor"]:
            if isinstance(args.get(key), str):
                args[key] = handles[args[key]]
        tool = tools[call["name"]]
        Draft202012Validator(tool["inputSchema"]).validate(args)
        result = rpc("tools/call", call)
        body = result["structuredContent"]
        Draft202012Validator(tool["outputSchema"]).validate(body)
        assert json.loads(result["content"][0]["text"]) == body
        assert result.get("isError", False) == (body["status"] == "error")
        expected = case["expected"]
        for key in ["networkId", "cursor"]:
            if key in expected:
                handles[expected[key]] = body[key]
                expected[key] = body[key]
        if case["id"] == "timeout" and body["status"] == "complete":
            assert body["verdict"] == "sat"
        elif case["id"] == "missing":
            assert body["diagnostics"][0]["code"] == "MISSING_INPUT"
        else:
            assert body == expected, (case["id"], body)
    print(f'Passed {len(examples)} tool calls, {len(tools)} definitions and {len(resources)} resources.')

    if options.rulers:
        # The binary implementation also has a length port. Ask for the common
        # output so the two response objects can be compared directly.
        results = []
        for name in ["GolombRuler", "GolombRulerBLB"]:
            source = (root / f"Language/examples/{name}.logic").read_text(encoding="utf8")
            source = source.replace("TOP GolombRuler<4, 3, 11>", "TOP GolombRuler<6, 4, 25>")
            answer = rpc("tools/call", {"name": "logic_solve", "arguments": {
                "network": {"source": source}, "inputs": {"gap": "?"}, "require": {"valid": 1},
                "select": ["valid"], "mode": "all", "limits": {"timeMs": 120000}
            }})["structuredContent"]
            assert answer.get("count") == "10" and answer["status"] == "complete", answer
            results.append(answer)
        assert results[0] == results[1]
        print("Both seven-mark rulers returned identical complete sets of 10 assignments.")


try:
    main()
finally:
    child.stdin.close()
    try:
        child.wait(5)
    except subprocess.TimeoutExpired:
        child.terminate()
