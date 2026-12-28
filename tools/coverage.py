"""Report actual instrumented line and branch counts, failing on regressions."""
import json
from pathlib import Path
import xml.etree.ElementTree as ET

files = list(Path("TestResults").rglob("coverage.cobertura.xml"))
r = ET.parse(max(files, key=lambda f: f.stat().st_mtime)).getroot()
ui = json.loads(Path("coverage/coverage-summary.json").read_text())["total"]
failed = False
print("| Production code | Lines | Branches |")
print("| --- | ---: | ---: |")
for name in ["Server", "Angular"]:
    values = []
    for kind, minimum in [("lines", 95), ("branches", 80 if name == "Server" else 85)]:
        if name == "Server":
            hit, total = (int(r.attrib[f"{kind}-{k}"]) for k in ("covered", "valid"))
        else:
            hit, total = (ui[kind][k] for k in ("covered", "total"))
        pct = 100 * hit / total
        failed |= pct < minimum
        values.append(f"{hit}/{total} ({pct:.2f}%)")
    print("|", name, "|", " | ".join(values), "|")
for package in r.findall("./packages/package"):
    print(f"| {package.get('name')} | {float(package.get('line-rate')):.2%} | {float(package.get('branch-rate')):.2%} |")
    if package.get("name") in ("Domain", "Application"):
        failed |= float(package.get("line-rate")) < .99
raise SystemExit(int(failed))
