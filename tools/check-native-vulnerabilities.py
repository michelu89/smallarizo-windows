import json
import pathlib
import sys
import urllib.request

root = pathlib.Path(__file__).resolve().parent.parent
versions = {}
for line in (root / "native" / "versions.env").read_text().splitlines():
    key, sep, value = line.partition("=")
    if sep:
        versions[key.strip()] = value.strip()

accepted = {}
for line in (root / "tools" / "native-vulnerabilities-accepted.txt").read_text(encoding="utf-8").splitlines():
    identifier, _, reason = line.partition(" ")
    if identifier:
        accepted[identifier] = reason

found = []
for key in sorted(k for k in versions if k.endswith("_COMMIT")):
    library = key.removesuffix("_COMMIT")
    commit = versions[key]
    request = urllib.request.Request(
        "https://api.osv.dev/v1/query",
        data=json.dumps({"commit": commit}).encode(),
        headers={"Content-Type": "application/json"},
    )
    with urllib.request.urlopen(request, timeout=30) as response:
        vulnerabilities = json.load(response).get("vulns", [])
    print(f"{library.lower()} {versions.get(library + '_TAG', '?')} ({commit[:12]}): {len(vulnerabilities)} known vulnerabilities")
    for vulnerability in vulnerabilities:
        aliases = ", ".join(vulnerability.get("aliases", []))
        status = "accepted" if vulnerability["id"] in accepted else "open"
        print(f"  [{status}] {vulnerability['id']} {aliases} {vulnerability.get('summary', '')}".rstrip())
        if status == "open":
            found.append(vulnerability["id"])

sys.exit(1 if found else 0)
