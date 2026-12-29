"""Create one data-only release. Run check-community-rules.py before publishing."""
import json
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
data = root / "data"
pack = json.loads((data / "community-rules.json").read_text(encoding="utf-8"))
profiles = json.loads((data / "creators.json").read_text(encoding="utf-8"))
if "deletedRuleIds" in pack:
    raise ValueError("Personal deletion history is not valid in a community release")
if not re.fullmatch(r"[0-9]{4}\.[0-9]{1,2}\.[0-9]{1,2}\.[0-9]+", pack["packVersion"]):
    raise ValueError("Use YYYY.M.D.revision for community data")
target = root / "artifacts" / "DivineTrade-community.json"
target.parent.mkdir(exist_ok=True)
target.write_text(json.dumps(dict(format=1, profiles=profiles, pack=pack),
                             ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
print(target.name, pack["packVersion"])
