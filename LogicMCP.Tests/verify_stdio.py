"""End-to-end check with jsonschema 4. Use --server FILE to test a standalone EXE."""
import argparse
import json
from pathlib import Path
import subprocess
from xml.etree import ElementTree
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


def check_diagnostics():
    net = {"source": "TOP oneHot<4>"}
    def invalid(tool, args, expected):
        reply = rpc("tools/call", {"name": tool, "arguments": args})
        error = reply["structuredContent"]["diagnostics"][0]
        assert reply["isError"] and error["code"] == "INVALID_ARGUMENT", error
        assert error["pointer"] == expected, error
        value = args
        for segment in expected.split("/")[1:]:
            value = value[segment.replace("~1", "/").replace("~0", "~")]
        return value

    for tool, fields in [
        ("logic_validate", {}), ("logic_evaluate", {"inputs": {"x": 0}}),
        ("logic_analyze", {"paths": ["ok"]}), ("logic_truth_table", {"inputs": {"x": "?"}}),
        ("logic_solve", {"inputs": {"x": "?"}, "mode": "all", "require": {"ok": 1}})
    ]:
        assert invalid(tool, dict(network=net, limits={"timeMs": 0}, **fields), "/limits/timeMs") == 0
    for args, pointer, value in [
        ({"network": net, "limits": {"memoryMiB": -1}}, "/limits/memoryMiB", -1),
        ({"network": net, "limits": {"other": 1}}, "/limits/other", 1),
        ({"network": {"sourc": "oops"}}, "/network/sourc", "oops"),
        ({"network": net, "limits": {"a/b~c": 7}}, "/limits/a~1b~0c", 7),
        ({"network": net, "~1/": 2}, "/~01~1", 2)
    ]:
        assert invalid("logic_validate", args, pointer) == value
    assert invalid("logic_evaluate", {"network": net, "inputs": {"x": 1, "a/b": 3}}, "/inputs/a~1b") == 3
    assert invalid("logic_truth_table", {"network": net, "inputs": {"x": "?"}, "stats": 1}, "/stats") == 1
    for bad, good, expression in [("|", "#", "x | 1"), ("~", "!", "~x")]:
        source = "CELL Try(x[4]) -> (y[4]) {\n    y = " + expression + "\n}\nTOP Try"
        def validate(text):
            return rpc("tools/call", {"name": "logic_validate", "arguments": {"network": {"source": text}}})
        reply = validate(source)
        diag = reply["structuredContent"]["diagnostics"][0]
        assert reply["isError"] and diag["code"] == "INVALID_NETWORK" and good in diag["hint"], diag
        assert diag["line"] == 2 and diag["column"] == source.splitlines()[1].index(bad) + 1
        assert validate(source.replace(bad, good))["structuredContent"]["status"] == "complete"
    print("Nested diagnostic pointers and operator repairs passed.")


def check_stats(tools):
    def run(tool, args):
        Draft202012Validator(tools[tool]["inputSchema"]).validate(args)
        reply = rpc("tools/call", {"name": tool, "arguments": args})
        body = reply["structuredContent"]
        Draft202012Validator(tools[tool]["outputSchema"]).validate(body)
        assert not reply.get("isError") and body == json.loads(reply["content"][0]["text"])
        return body

    net = {"example": "Countdown"}
    args = dict(network=net, inputs={"start": "?", "dark": "?"}, mode="all",
                require={"valid": 1}, select=["Countdown.digit", "seen"])
    for index, count in enumerate([4, 1, 0]):
        args["require"][f"seen[{index}]"] = "0x6d"
        answer = run("logic_solve", args)
        assert answer["count"] == str(count) and "stats" not in answer
        if index == 1:
            row = answer["rows"][0]
            assert row["inputs"] == {"start": 6, "dark": 16}
            assert row["values"]["Countdown.digit"] == [6, 5, 4] and row["values"]["seen"] == [109, 109, 102]
        measured = run("logic_solve", dict(args, stats=True))
        stats = measured.pop("stats")
        assert stats["freeInputBits"] == 11 and stats["gateCount"] > 0 and stats["timeLimitMs"] == 10000
        assert stats["backend"] == "BitParallel" and measured == answer
    args = dict(network={"source": "TOP oneHot<4>"}, inputs={"x": "0b1?0?"})
    for mode in ["exists", "one", "all", "count"]:
        query = dict(args, mode=mode, require={"ok": 1})
        plain = run("logic_solve", query)
        assert run("logic_solve", dict(query, stats=False)) == plain
        measured = run("logic_solve", dict(query, stats=True))
        assert measured.pop("stats")["freeInputBits"] == 2 and plain == measured
    page = run("logic_truth_table", dict(args, stats=True, pageSize=2, limits={"timeMs": 999999}))
    assert page["status"] == "partial" and page["stats"]["timeLimitMs"] == 300000
    last = run("logic_truth_table", {"cursor": page["cursor"]})
    assert last["count"] == "4" and last["stats"]["compileMs"] == 0 and last["stats"]["freeInputBits"] == 2
    assert page["rows"] + last["rows"] == run("logic_truth_table", args)["rows"]
    early = run("logic_truth_table", dict(args, stats=True, network={"source": "x" * 4097}))
    assert early["stoppedBy"] == "expansion" and early["stats"]["searchMs"] == 0
    assert "freeInputBits" not in early["stats"]
    print("Countdown, all solve modes, per-page statistics and early stops passed.")


def main():
    info = rpc("initialize", {"protocolVersion": "2025-11-25", "capabilities": {},
                             "clientInfo": {"name": "ContractTest", "version": "1.0"}})
    assert info["serverInfo"]["name"] == "LogicMCP"
    assert info["serverInfo"]["version"] == ElementTree.parse(root / "Directory.Build.props").findtext(".//Version")
    send({"method": "notifications/initialized"})
    tools = {t["name"]: t for t in rpc("tools/list", {})["tools"]}
    check_diagnostics()
    check_stats(tools)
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
