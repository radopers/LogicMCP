"""Check the interface artifacts. Requires Python 3.10+ and jsonschema 4.
Reference calculations only. This does not invoke an MCP server or compiler.
"""
from hashlib import sha256
from itertools import accumulate, combinations, product
import json
from pathlib import Path
import re

from jsonschema import Draft202012Validator as Validator

root = Path(__file__).resolve().parent


def read(name):
    return (root / name).read_text(encoding="utf8")


def unique(pairs):
    assert len(dict(pairs)) == len(pairs), "Duplicate JSON key"
    return dict(pairs)


def parse(text):
    return json.loads(text, object_pairs_hook=unique)


catalog = parse(read("tools.json"))["tools"]
examples = parse(read("Examples.json"))


def check_required_fields(schema):
    # Hermes MCP normalization removes required names absent from the
    # same node's properties. This also applies inside if, else and not.
    if isinstance(schema, list):
        for item in schema:
            check_required_fields(item)
    elif isinstance(schema, dict):
        absent = set(schema.get("required", [])) - schema.get("properties", {}).keys()
        assert not absent, f"Client would drop required names {absent} in {schema}"
        for item in schema.values():
            check_required_fields(item)


schemas = {}
for tool in catalog:
    check_required_fields(tool["inputSchema"])
    for key in ("inputSchema", "outputSchema"):
        schema = tool[key]
        Validator.check_schema(schema)
        schemas[tool["name"], key] = Validator(schema)
assert len(schemas) == 12
calls = {c["id"]: c["call"] for c in examples}
out = {c["id"]: c["expected"] for c in examples}
assert len(examples) == len(calls) == 22
for name, call in calls.items():
    schemas[call["name"], "inputSchema"].validate(call["arguments"])
    schemas[call["name"], "outputSchema"].validate(out[name])
    assert (out[name]["status"] == "error") == (name == "missing")

for key, filename in [("check-GolombRuler", "GolombRuler"), ("check-Add", "FullAdder"),
                      ("table", "WordOps"), ("abc", "SHA256")]:
    assert calls[key]["arguments"]["network"]["source"] == read(f"../Language/examples/{filename}.logic")

html = read("Workbench.html")
assert parse(html.split('id="data">')[1].split("</script>")[0]) == examples
spec = read("LogicMCP.md")
for link in re.findall(r"\]\(([^)]+)\)", spec):
    if not link.startswith("https://"):
        assert (root / link).is_file(), link
for text in re.findall(r"```json\n(.*?)\n```", spec, re.S):
    item = parse(text)
    assert item in calls.values() or item in out.values(), item
request, reply = map(parse, read("Exchange.jsonl").splitlines())
assert request["method"] == "tools/call" and request["id"] == reply["id"]
assert all(request["params"][k] == v for k, v in calls["library"].items())
assert parse(reply["result"]["content"][0]["text"]) == reply["result"]["structuredContent"] == out["library"]
assert reply["result"]["isError"] is False

bad_inputs = [
    ("rulers", {"stats": "true"}), ("table", {"stats": 1}), ("page2", {"stats": True}),
    ("rulers", {"network": {"example": "std"}}),
    ("rulers", {"network": {"example": "GolombRuler", "source": "TOP oneHot<4>"}}),
    ("rulers", {"network": {"example": "GolombRuler", "libraries": []}}),
    ("table", {"cursor": "demo-next"}),
    ("rulers", {"inputs": {"gap": None}}), ("rulers", {"network": {"path": "file.logic"}}),
    ("rulers", {"require": {}}), ("rulers", {"require": {"valid": "?"}}),
    ("rulers", {"pageSize": 0}), ("rulers", {"mode": "exists"}),
    ("rulers", {"cursor": "demo-next"}), ("rulers", {"unknown": []}),
    ("count", {"pageSize": 1}), ("rulers", {"inputs": {"gap": [True]}}),
    ("page2", {"network": "demo-ruler"}), ("page2", {"cursor": ""}),
    ("carry", {"inputs": {"A": "?"}}), ("carry", {"inputs": {"A": 2**53}}),
    ("table", {"require": {"y": 1}}), ("dependency", {"paths": []}),
    ("check-Add", {"network": "demo-add"}), ("slice", {"select": ["Sum", "Sum"]})
]
bad_outputs = [
    ("timeout", {"verdict": "unsat"}), ("one", {"rows": []}),
    ("rulers", {"verdict": "unsat"}), ("count", {"count": "0"}),
    ("count", {"count": 4}), ("page1", {"cursor": ""}),
    ("page1", {"verdict": "unknown"}), ("missing", {"diagnostics": []})
]
for key, changes in bad_inputs:
    c = calls[key]
    assert not schemas[c["name"], "inputSchema"].is_valid(c["arguments"] | changes), key
for key, fields in [("rulers", ("network", "inputs", "require", "mode")), ("table", ("network", "inputs"))]:
    c = calls[key]
    schema = schemas[c["name"], "inputSchema"]
    assert schema.is_valid({"cursor": "demo-next"})
    assert not schema.is_valid({})
    for field in fields:
        assert not schema.is_valid({k: v for k, v in c["arguments"].items() if k != field}), field
for key, changes in bad_outputs:
    assert not schemas[calls[key]["name"], "outputSchema"].is_valid(out[key] | changes), key

# Every input in the original domain, independently using pairs of mark positions.
rulers = []
for g in product(range(8), repeat=4):
    marks = list(accumulate(g, initial=0))
    distances = [b-a for a, b in combinations(marks, 2)]
    if 0 not in distances and len(set(distances)) == 10 and marks[-1] <= 11:
        rulers.append({"inputs": {"gap": list(g)}, "values": {"length": marks[-1], "GolombRuler.mark": marks}})
assert rulers == out["rulers"]["rows"] == out["page1"]["rows"] + out["page2"]["rows"]
assert [r for r in rulers if r["inputs"]["gap"][0] == 2] == out["fixed"]["rows"]
assert out["one"]["rows"][0] in rulers and all(r["values"]["length"] == 11 for r in rulers)
assert out["short"]["verdict"] == "unsat" and out["count"]["count"] == str(len(rulers)) == "4"
assert out["page1"]["count"] == "2" and out["page2"]["count"] == "4"
assert out["page1"]["cursor"] == calls["page2"]["arguments"]["cursor"]
assert out["timeout"]["verdict"] == "unknown"
# Also check the wider domain for a length limit of ten.
assert not any(len({b-a for a, b in combinations((0, *m), 2)}) == 10
               for m in combinations(range(1, 11), 4))
g = calls["invalid"]["arguments"]["inputs"]["gap"]
assert out["invalid"]["values"]["GolombRuler.distances"] == [
    sum(g[i:i+s]) for s in range(1, 5) for i in range(5-s)]

for key in ("bits", "counterexample", "slice"):
    expected = []
    for a, b, cin in product(range(16), range(16), range(2)):
        carry, total = divmod(a+b+cin, 16)
        if {"bits": a in (8, 9, 12, 13) and b == 7 and cin == 0 and carry,
            "counterexample": b == 0 and carry,
            "slice": b == 3 and cin == 0 and f"{total:04b}"[1:3] == "10"}[key]:
            expected.append({"inputs": {"A": a, "B": b, "Cin": cin}, "values": {"Sum": total, "Cout": carry}})
    assert expected == out[key]["rows"]
assert [r["inputs"]["level"] for r in out["condition"]["rows"]] == list(range(5, 10))
assert [r["values"]["y"] for r in out["table"]["rows"]] == [2, 3, 4, 12]
assert out["wide"]["values"]["y"] == calls["wide"]["arguments"]["inputs"]["a"]
assert "".join(f"{w:08x}" for w in out["abc"]["values"]["digest"]) == sha256(b"abc").hexdigest()
print(f"{len(schemas)} schemas, {len(examples)} exchanges, {len(bad_inputs)+len(bad_outputs)} rejection checks passed.")
print("Reference calculations, example sources, documentation and embedded data agree.")
