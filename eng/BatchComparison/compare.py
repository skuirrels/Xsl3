from pathlib import Path
import json
import os
import statistics as s
import subprocess
import sys

root=Path(sys.argv[1])
phase=sys.argv[2]
env=os.environ.copy()
for key in ("DOTNET_TieredCompilation", "COMPlus_TieredCompilation", "DOTNET_TieredPGO", "COMPlus_TieredPGO"):
    env.pop(key,None)
sheet_dir=Path.cwd()/"bench/corpus/xslt30/micro"
individual=[
    ("join","join",44000,"reader"), ("join","join",2200,"reader"),
    ("sum","keys",44000,"reader"), ("sum","join",44000,"reader"),
]
combined=[
    ("combined","join",44000,"reader"), ("combined","keys",44000,"reader"), ("combined","grouping",44000,"reader"),
    ("combined","join",2200,"reader"), ("combined","keys",2200,"reader"), ("combined","grouping",2200,"reader"),
    ("combined","identity",44000,"reader"),
]
observations=[]
for variant,workload,size,mode in individual if phase=="individual" else combined:
    pair_results={"base":[],variant:[]}
    for round_index in range(4):
        order=("base",variant) if round_index%2==0 else (variant,"base")
        for cohort in order:
            result=json.loads(subprocess.check_output((
                "dotnet", str(root/cohort/"PerfProbe.dll"),"bench",str(root/f"orders-{size}.xml"),
                str(sheet_dir/f"{workload}.xsl"),mode,"5",
            ), env=env,text=True))
            pair_results[cohort].append(result)
    flat=pair_results["base"]+pair_results[variant]
    assert len({r["runtime"] for r in flat})==1 and len({r["fingerprint"] for r in flat})==1
    print(variant,workload,size,mode,flat[0]["runtime"],flat[0]["fingerprint"],flush=True)
    all_times=[]
    for cohort,items in pair_results.items():
        times=[s.median(r["time"]) for r in items]
        all_times.append(times)
        print(cohort,"ms (median/min/max)", [round(x,3) for x in [s.median(times),min(times),max(times)]],
              "compile ms",round(s.median([s.median(r["compile"]) for r in items]),3),
              "allocated MiB",round(s.median([s.median(r["allocated"]) for r in items])/2**20,3),flush=True)
    print("AB, BA, AB, BA deltas %", [round(100*(b/a-1),2) for a,b in zip(*all_times)],flush=True)
    observations.append(dict(variant=variant,workload=workload,size=size,mode=mode,results=pair_results))
    (root/f"{phase}.json").write_text(json.dumps(observations,indent=2))
