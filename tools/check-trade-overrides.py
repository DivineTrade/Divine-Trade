#!/usr/bin/env python3
"""Check reviewed trade metadata offline against the shipped official catalog."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1]
def no_duplicates(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate JSON key {key}")
        result[key] = value
    return result

d = json.loads((root / "data/trade-stat-overrides.json").read_text(), object_pairs_hook=no_duplicates)
catalog = json.loads((root / "data/trade-stats.en.json").read_text())
entries = {e["id"]: e["text"] for g in catalog["result"] for e in g["entries"]}
def normalized(text):
    return text.lower().replace("+#", "#").strip()

assert d["schemaVersion"] == 1 and d["gameVersion"]
assert len({r["key"] for r in d["contextRules"]}) == len(d["contextRules"])
selectors = [{k: v for k, v in r.items() if k not in {"key", "local", "preferredHash", "allowedHashes", "fallbackReplacement", "negativeUnits"}} for r in d["contextRules"]]
assert len({json.dumps(r, sort_keys=True) for r in selectors}) == len(selectors)
ids = set(d["pseudoIds"].values()) | set(d["rarityAggregateIds"]) | set(d["additiveIds"])
for alias in d["aliases"]:
    assert alias["clipboardTemplate"].count("#") == alias["tradeTemplate"].count("#") == 1
    assert any(normalized(t) == normalized(alias["tradeTemplate"]) for t in entries.values()), alias
for template in d["signedTemplates"]:
    assert any(normalized(t) == normalized(template) for t in entries.values()), template
for rule in d["contextRules"]:
    template = rule["template"]
    if rule.get("local"):
        template += " (Local)"
    if rule.get("fallbackReplacement"):
        a, b = rule["fallbackReplacement"]
        template = template.replace(a, b)
    assert rule["preferredHash"] in rule["allowedHashes"]
    for h in rule["allowedHashes"]:
        id_ = "explicit.stat_" + h
        ids.add(id_)
        assert id_ in entries, (rule["key"], id_)
        assert normalized(entries[id_]) == normalized(template), (rule["key"], entries[id_], template)
for element, hash_ in d["elementalHashes"].items():
    id_ = "explicit.stat_" + hash_
    ids.add(id_)
    assert normalized(entries[id_]) == normalized(f"Adds # to # {element} Damage"), id_
assert ids <= entries.keys(), sorted(ids - entries.keys())
print(f"PASS: {len(d['contextRules'])} context rules, {len(d['aliases'])} aliases, {len(ids)} verified official IDs.")
