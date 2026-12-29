#!/usr/bin/env python3
"""Review an authorized local trade data/stats snapshot; no network access."""
import argparse
import json
from pathlib import Path
import tempfile
import os

TARGET = Path(__file__).resolve().parents[1] / "data" / "trade-stats.en.json"
MAX_BYTES = 16 * 1024 * 1024

def load(path):
    if not 0 < path.stat().st_size <= MAX_BYTES:
        raise ValueError(f"{path.name}: invalid file size")
    raw = path.read_bytes()
    def unique(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError(f"duplicate JSON key {key}")
            result[key] = value
        return result
    doc = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=unique)
    groups = doc.get("result") if isinstance(doc, dict) else None
    if not isinstance(groups, list) or not groups:
        raise ValueError("expected result groups")
    stats = {}
    seen = set()
    for group in groups:
        if not isinstance(group, dict) or not isinstance(group.get("entries"), list):
            raise ValueError("invalid result group")
        key = group.get("id")
        if not isinstance(key, str) or not key or key in seen:
            raise ValueError("invalid or duplicate group id")
        seen.add(key)
        for entry in group["entries"]:
            if not isinstance(entry, dict):
                raise ValueError("invalid stat entry")
            sid, text = entry.get("id"), entry.get("text")
            if not isinstance(sid, str) or not sid.startswith(key + ".") or not isinstance(text, str) or not text.strip():
                raise ValueError("invalid stat id or text")
            stats.setdefault(sid, set()).add(text)
    if not stats or not {"explicit", "implicit", "pseudo"} <= seen:
        raise ValueError("incomplete stat catalog")
    return raw, stats

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("snapshot", type=Path)
    parser.add_argument("--apply", action="store_true", help="replace bundled source data only after review")
    args = parser.parse_args()
    raw, current = load(args.snapshot)
    _, old = load(TARGET)
    added, removed = current.keys() - old.keys(), old.keys() - current.keys()
    changed = {key for key in current.keys() & old.keys() if current[key] != old[key]}
    print(f"IDs: {len(old)} -> {len(current)}")
    for label, keys in [("added", added), ("removed", removed), ("changed text", changed)]:
        print(f"{label}: {len(keys)}")
        for key in sorted(keys):
            print("  " + key)
    if not args.apply:
        print("Review only: no files changed.")
        return
    if len(current) < len(old) * .8:
        raise ValueError("catalog shrank by more than 20%; investigate partial data before updating")
    temp = None
    try:
        with tempfile.NamedTemporaryFile(dir=TARGET.parent, prefix=".trade-stats-", delete=False) as file:
            temp = Path(file.name)
            file.write(raw)
        load(temp)
        os.replace(temp, TARGET)
        print("Bundled catalog updated. Run Core tests and review community rules before releasing.")
    finally:
        if temp is not None and temp.exists():
            temp.unlink()

if __name__ == "__main__":
    main()
