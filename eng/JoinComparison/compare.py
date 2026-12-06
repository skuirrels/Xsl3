import collections
import json
import os
from pathlib import Path
import statistics as stats
import subprocess
import sys

root = Path(sys.argv[1])
sheet_dir = Path.cwd() / "bench/corpus/xslt30/micro"
profile = sys.argv[2]
env = os.environ.copy()
for key in ("DOTNET_TieredCompilation", "COMPlus_TieredCompilation", "DOTNET_TieredPGO", "COMPlus_TieredPGO"):
    env.pop(key, None)
if profile == "tiering-off":
    env["DOTNET_TieredCompilation"] = "0"
cases = [("join", 44000, "reader"), ("grouping", 44000, "reader"), ("join", 2200, "reader")]
reports = []
for name, size, mode in cases:
    observations = collections.defaultdict(list)
    for round_index in range(6):
        order = ("base", "candidate") if round_index % 2 == 0 else ("candidate", "base")
        for variant in order:
            result = json.loads(subprocess.check_output([
                "dotnet", str(root / variant / "PerfProbe.dll"), "bench",
                str(root / f"orders-{size}.xml"), str(sheet_dir / f"{name}.xsl"), mode, "5",
            ], text=True, env=env))
            observations[variant].append(result)
    flat = observations["base"] + observations["candidate"]
    assert len({x["runtime"] for x in flat}) == len({x["fingerprint"] for x in flat}) == 1
    row = dict(name=name, size=size, mode=mode, result=observations)
    reports.append(row)
    print(name, size, mode, flat[0]["fingerprint"], flat[0]["runtime"], flush=True)
    for variant, runs in observations.items():
        times = [stats.median(r["time"]) for r in runs]
        compile_times = [stats.median(r["compile"]) for r in runs]
        allocs = [stats.median(r["allocated"]) for r in runs]
        print(variant, "ms", [round(x,3) for x in [stats.median(times), min(times), max(times)]],
              "compile ms", [round(x,3) for x in [stats.median(compile_times), min(compile_times), max(compile_times)]],
              "MiB", round(stats.median(allocs)/2**20, 3), "W", times, flush=True)
    deltas = [(stats.median(b["time"]) / stats.median(a["time"]) - 1) * 100
        for a,b in zip(observations["base"], observations["candidate"])]
    print("paired delta%", [round(v, 2) for v in deltas], flush=True)
    (root / f"paired-{profile}.json").write_text(json.dumps(reports, indent=2))
