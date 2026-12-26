from pathlib import Path
from statistics import median
import json,sys,subprocess,os
root=Path(sys.argv[1]).resolve()
data={}
env=os.environ.copy()
for name in ('DOTNET_TieredPGO','DOTNET_TieredCompilation','COMPlus_TieredPGO','COMPlus_TieredCompilation','XSL3_STREAM_STRICT','XSL3_COMPACT_TREE'):
    env.pop(name,None)
for i in range(4):
    for version in ['base','batch'][::1 if i%2==0 else -1]:
        print('pair',i+1,version,flush=True)
        result=subprocess.check_output(['dotnet',str(root/version/'Probe.dll')],text=True,env=env)
        rows=[json.loads(t) for t in result.splitlines()]
        assert len(rows)==10
        (root/f'{version}-{i}.json').write_text(json.dumps(rows,indent=2))
        for r in rows:
            data.setdefault((r['label'],r['n']),dict(base=[],batch=[]))[version].append(r)
assert len(data)==10
for k,v in data.items():
    a,b=v.values()
    assert len(a)==len(b)==4
    assert len({(r['runtime'],r['sourceHash'],r['hash']) for r in a+b})==1
    print(k,a[0]['runtime'],a[0]['hash'])
    for name,scale in [('ms',1),('bytes',2**20)]:
        x,y=[[r[name]/scale for r in g] for g in (a,b)]
        print(name,round(median(x),4),round(median(y),4),round((median(y)/median(x)-1)*100,2),[round(t,3) for t in x],[round(t,3) for t in y])
