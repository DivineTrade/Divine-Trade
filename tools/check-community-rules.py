"""Offline developer prototype. Requires jsonschema. No network or game parser."""
import argparse
import datetime
import json
import math
from decimal import Decimal
from pathlib import Path
import sys
from jsonschema import Draft202012Validator

ROOT = Path(__file__).resolve().parent.parent
LIMIT = 256 * 1024

def load(path, bounded=True):
    def pairs(xs):
        result = {}
        for k, v in xs:
            if k in result:
                raise ValueError(f"duplicate JSON key: {k}")
            result[k] = v
        return result
    def reject(s):
        raise ValueError(f"invalid numeric constant: {s}")
    data = path.read_bytes()
    if bounded and len(data) > LIMIT:
        raise ValueError(f"{path.name}: exceeds 256 KiB")
    return json.loads(data.decode("utf-8-sig"), object_pairs_hook=pairs, parse_constant=reject)

def canonical(s):
    # Equivalent sign notation for catalogue placeholders, not actual values.
    return " ".join(s.split()).casefold().replace("+#", "#")

def validate(pack, catalog=None):
    schema = load(ROOT / "data" / "community-rules.schema.json")
    Draft202012Validator.check_schema(schema)
    # Bound recursion before recursive schema validation.
    def limit_tree(n, depth=1):
        if depth > 16:
            raise ValueError("JSON nesting exceeds 16")
        if isinstance(n, dict):
            for v in n.values(): limit_tree(v, depth+1)
        elif isinstance(n, list):
            for v in n: limit_tree(v, depth+1)
        elif isinstance(n, float) and not math.isfinite(n):
            raise ValueError("nonfinite number")
    limit_tree(pack)
    errors = list(Draft202012Validator(schema).iter_errors(pack))
    if errors:
        raise ValueError("; ".join(f"{e.json_path}: {e.message[:300]}" for e in errors[:5]))
    datetime.date.fromisoformat(pack["reviewedAt"])
    def unique(xs, label):
        ids = [x["id"] for x in xs]
        if len(set(ids)) != len(ids): raise ValueError(f"duplicate {label} ID")
        return set(ids)
    creator_catalog = load(ROOT / "data" / "creators.json")
    catalog_schema = schema["properties"]["creators"]
    catalog_schema.update(minItems=1, maxItems=500)
    catalog_schema["items"]["properties"]["id"]["pattern"] = "^(?!local-)[a-z0-9][a-z0-9.-]{0,79}$"
    error = next(Draft202012Validator(catalog_schema).iter_errors(creator_catalog), None)
    if error: raise ValueError(f"creators.json {error.json_path}: {error.message[:300]}")
    creators = set()
    for profiles in (creator_catalog, pack.get("creators", [])):
        creators.update(unique(profiles, "creator"))
        names, urls = set(), set()
        for profile in profiles:
            credential = profile.get("credential", "")
            if credential != credential.strip() or (credential and not credential.isprintable()):
                raise ValueError("Invalid creator credential")
            name = profile.get("name", "").casefold()
            if name and (name != name.strip() or name in names or not name.isprintable()):
                raise ValueError("Invalid or duplicate creator name")
            names.add(name)
            for link in profile.get("links", {}).values():
                url = link.rstrip("/")
                if url in urls or url.endswith("."): raise ValueError("Invalid or duplicate creator URL")
                urls.add(url)
    for entry in pack.get("strategies", []) + pack["rules"]:
        period = entry.get("validity")
        if period:
            if not period["league"].strip() or period["league"].strip()!=period["league"]:
                raise ValueError("Invalid league name")
            if "days" in period:
                datetime.datetime.strptime(period["startUtc"], "%Y-%m-%dT%H:%M:00Z")
    guides = unique(pack.get("strategies", []), "strategy")
    for guide in pack.get("strategies", []):
        if "creatorId" in guide and guide["creatorId"] not in creators: raise ValueError("Unknown guide creator")
    for rule in pack["rules"]:
        if set(rule.get("strategyIds", [])) - guides or ("strategyId" in rule and rule["strategyId"] not in guides):
            raise ValueError("Unknown strategy reference")
        if "creatorId" in rule and rule["creatorId"] not in creators: raise ValueError("Unknown creator ID")
    source_ids = unique(pack["sources"], "source")
    unique(pack["rules"], "rule")
    # The schema already validates the operator shape, required fields and
    # numeric limits. Inspect those shapes here only for cross-field checks
    # that JSON Schema cannot express and for counting nested conditions.
    operators = {key: value for entry in schema["$defs"]["condition"]["oneOf"]
                 for key, value in entry["properties"].items()}
    max_depth = schema["x-divineTrade"]["maxConditionDepth"]
    max_nodes = schema["x-divineTrade"]["maxConditionNodes"]
    count = 0
    def visit(node, rid, depth=1):
        nonlocal count
        count += 1
        if depth > max_depth: raise ValueError(f"{rid}: condition depth > {max_depth}")
        key, val = next(iter(node.items()))
        definition = operators[key]
        fields = definition.get("properties", {})
        if definition.get("items", {}).get("$ref") == "#/$defs/condition":
            for child in val: visit(child, rid, depth+1)
        elif "filters" in fields:
            if "min" in val and "max" in val and val["min"]>val["max"]:
                raise ValueError(f"{rid}: invalid group bounds")
            for child in val["filters"]:
                visit({"tradeStat":child["tradeStat"]},rid,depth+1)
        elif definition.get("$ref") == "#/$defs/condition":
            visit(val, rid, depth+1)
        elif definition.get("type") == "object" or key == "tradeStat":
            for lo, hi in (("min", "max"), ("minTier", "maxTier")):
                if lo in val and hi in val and val[lo] > val[hi]:
                    raise ValueError(f"{rid}: {lo} > {hi}")
            if key == "tradeStat":
                stat_id = val["id"]
                if catalog is not None and stat_id not in catalog:
                    raise ValueError(f"{rid}: unknown catalogue ID {stat_id}")
                if stat_id.startswith("pseudo.") and set(val)-{"id","min","max"}:
                    raise ValueError(f"{rid}: pseudo stat cannot have kind, tier or source")
        elif any(not s.strip() or len(s.strip()) != len(s) for s in val):
            raise ValueError(f"{rid}: empty/whitespace-padded selector")
    categories = unique(load(ROOT / "data" / "highlight-categories.json"),"category")
    for r in pack["rules"]:
        notes = r["reviewNotes"]
        if not notes.strip() or notes != notes.strip() or any(ord(c) < 32 or 127 <= ord(c) <= 159 for c in notes):
            raise ValueError(f"{r['id']} reviewNotes must contain text without surrounding whitespace or control characters")
        if r["category"] not in categories: raise ValueError(f"{r['id']}: unknown category")
        if "createdAt" in r: datetime.datetime.fromisoformat(r["createdAt"].replace("Z","+00:00"))
        if not set(r["evidence"]) <= source_ids:
            raise ValueError(f"{r['id']}: unknown evidence ID")
        if r["reviewStatus"] != "personal" and not r["evidence"]:
            raise ValueError(f"{r['id']}: missing evidence")
        if not r["title"].strip() or not r["reason"].strip():
            raise ValueError(f"{r['id']}: empty visible text")
        before = count
        visit(r["when"], r["id"])
        if count-before > max_nodes: raise ValueError(f"{r['id']}: >{max_nodes} condition nodes")
    return count

def match(node, item):
    """Three-valued logic on *normalized observations*, not raw clipboard."""
    key, v = next(iter(node.items()))
    if key in ("all", "any"):
        a = [match(c, item) for c in v]
        if key == "all": return False if False in a else None if None in a else True
        return True if True in a else None if None in a else False
    if key == "not":
        t = match(v, item)
        return None if t is None else not t
    def bounds(value, d, lo="min", hi="max"):
        if lo not in d and hi not in d: return True
        if value is None: return None
        return (lo not in d or value >= d[lo]) and (hi not in d or value <= d[hi])
    if key in ("none","if","count","weightedSum"):
        filters = v["filters"]
        states = [match({"mod":entry["mod"]},item) for entry in filters]
        hits, unknown = states.count(True), states.count(None)
        if key=="none": return False if hits else None if unknown else True
        if key=="count":
            low,high=v.get("min",0),v.get("max",16)
            if hits+unknown<low or hits>high: return False
            if hits<low or hits+unknown>high: return None
            return True
        total=Decimal(0)
        uncertain=not item.get("modsComplete",False)
        for entry in filters:
            rule=entry["mod"]
            for mod in item.get("mods",[]):
                if canonical(mod["stat"])!=canonical(rule["stat"]): continue
                single={"mods":[mod],"modsComplete":True}
                identity=match({"mod":{k:rule[k] for k in ("stat","kind","source") if k in rule}},single)
                if identity is False: continue
                valid=match({"mod":rule},single)
                if valid is None or identity is None: uncertain=True
                elif key=="if" and not valid: return False
                elif key=="weightedSum" and valid:
                    if mod.get("value") is None: return None
                    total+=Decimal(str(mod["value"]))*Decimal(str(entry.get("weight",1)))
        if uncertain:return None
        return key=="if" or bounds(total,{k:Decimal(str(v[k])) for k in ("min","max") if k in v})
    if key in ("itemLevel","augmentableSockets","tabletUses","unrevealedModifiers"): return bounds(item.get(key), v)
    if key == "state":
        states = item.get("states")
        return None if states is None else bool(set(states) & set(v))
    if key == "mod":
        uncertain = not item.get("modsComplete", False)
        for mod in item.get("mods", []):
            if canonical(mod["stat"]) != canonical(v["stat"]): continue
            tests = [bounds(mod.get("value"), v), bounds(mod.get("tier"), v, "minTier", "maxTier")]
            for prop in ("kind","source"):
                if prop in v:
                    tests.append(None if mod.get(prop) is None else mod[prop] == v[prop])
            if False in tests: continue
            if None in tests: uncertain = True
            else: return True
        return None if uncertain else False
    if key == "uniqueName" and (item.get("rarity") != "Unique" or "Unidentified" in item.get("states", [])): return False
    value = item.get(key)
    return None if value is None else canonical(value) in {canonical(x) for x in v}

def run_fixtures(pack, fixtures):
    # Old normalized fixtures store English templates. Keep this projection
    # confined to those fixtures. The application resolves IDs from real items.
    stats = {x["id"]: x["text"] for g in load(ROOT/"data/trade-stats.en.json", False)["result"]
             for x in g["entries"]}
    def project(node):
        if isinstance(node, list): return [project(x) for x in node]
        if not isinstance(node, dict): return node
        if "tradeStat" in node:
            stat = dict(node["tradeStat"])
            stat["stat"] = stats[stat.pop("id")].removesuffix(" (Local)")
            return {**{k:v for k,v in node.items() if k!="tradeStat"}, "mod":stat}
        return {k:project(v) for k,v in node.items()}
    pack = project(pack)
    categories = {c["id"]: c for c in load(ROOT / "data" / "highlight-categories.json")}
    def eligible(rule,item):
        c = categories[rule["category"]]
        if c.get("identifiedUniqueOnly") and (item.get("rarity") != "Unique" or "Unidentified" in item.get("states", [])):
            return False
        return not c.get("excludedStates") or (item.get("states") is not None and not set(c["excludedStates"]).intersection(item["states"]))
    for f in fixtures:
        matched = sorted(r["id"] for r in pack["rules"] if r["enabled"] and eligible(r,f["item"]) and match(r["when"], f["item"]) is True)
        if matched != sorted(f["expected"]):
            raise ValueError(f"fixture {f['id']}: expected {f['expected']}, got {matched}")
        for rid, wanted in f.get("conditions", {}).items():
            rule = next(r for r in pack["rules"] if r["id"] == rid)
            got = match(rule["when"], f["item"])
            if got is not wanted:
                raise ValueError(f"fixture {f['id']}/{rid}: expected {wanted}, got {got}")
    return len(fixtures)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pack", type=Path, nargs="?", default=ROOT/"data"/"community-rules.json")
    parser.add_argument("--catalog", type=Path, help="Local official trade-stats.en.json; no fetch.")
    parser.add_argument("--fixtures", type=Path, help="Normalized offline test observations.")
    a = parser.parse_args()
    try:
        catalog = None
        if a.catalog:
            c = load(a.catalog, bounded=False)
            catalog = {x["id"] for g in c["result"] for x in g["entries"]}
        doc = load(a.pack)
        count = validate(doc, catalog)
        print(f"VALID: {len(doc['rules'])} rules; {sum(r['enabled'] for r in doc['rules'])} enabled in draft; {count} condition nodes.")
        print("Local catalogue IDs checked." if catalog is not None else "Catalogue check skipped (no local file supplied).")
        if a.fixtures: print(f"PASS: {run_fixtures(doc, load(a.fixtures))} normalized offline fixtures.")
        return 0
    except (ValueError, KeyError, TypeError, OSError, RecursionError, StopIteration) as e:
        print(f"INVALID: {e}",file=sys.stderr)
        return 1
if __name__ == "__main__":
    sys.exit(main())
