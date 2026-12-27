from pathlib import Path
from statistics import median
import json,sys,subprocess,os
root=Path(sys.argv[1]).resolve()
data={}
env=os.environ.copy()
for name in ('DOTNET_TieredPGO','DOTNET_TieredCompilation','COMPlus_TieredPGO','COMPlus_TieredCompilation','XSL3_STREAM_STRICT','XSL3_COMPACT_TREE'):
    env.pop(name,None)
for i in range(4):
    for version in ['old','candidate'][::1 if i%2==0 else -1]:
        print('pair',i+1,version,flush=True)
        result=subprocess.check_output(['dotnet',str(root/version/'Probe.dll')],text=True,env=env)
        rows=[json.loads(t) for t in result.splitlines()]
        assert len(rows)==10
        (root/f'{version}-{i}.json').write_text(json.dumps(rows,indent=2))
        for r in rows:
            data.setdefault((r['label'],r['n']),dict(old=[],candidate=[]))[version].append(r)
assert len(data)==10
for k,v in data.items():
    a,b=v.values()
    assert len(a)==len(b)==4
    assert len({(r['runtime'],r['sourceHash'],r['hash']) for r in a+b})==1
    print(k,a[0]['runtime'],a[0]['hash'])
    for name,scale in [('ms',1),('bytes',2**20)]:
        x,y=[[r[name]/scale for r in g] for g in (a,b)]
        print(name,round(median(x),4),round(median(y),4),round((median(y)/median(x)-1)*100,2),[round(t,3) for t in x],[round(t,3) for t in y])

xml=root/'small.xml'
subprocess.run(['dotnet',str(root/'old/Probe.dll'),'generate',str(xml)],env=env,check=True)
for mode in ('isolated','mixed','after-both'):
    data={'old':[],'candidate':[]}
    for i in range(4):
        for version in ['old','candidate'][::1 if i%2==0 else -1]:
            result=subprocess.check_output(['dotnet',str(root/version/'Probe.dll'),mode,str(xml)],text=True,env=env)
            data[version].append(json.loads(result))
            (root/f'{mode}-{version}-{i}.json').write_text(result)
    rows=data['old']+data['candidate']
    assert len({(r['runtime'],r['hash'],r['output']) for r in rows})==1
    print(mode,rows[0]['runtime'],rows[0]['hash'],rows[0]['output'],flush=True)
    for label,f in [('first350',lambda r:median(r['ms'][:350])),('initial',lambda r:median(r['ms'][350:451])),('steady',lambda r:median(r['ms'][2000:])),('all2500',lambda r:sum(r['ms'])),('all451',lambda r:sum(r['ms'][:451])+r['precedingMs'])]:
        a,b=[[f(r) for r in g] for g in data.values()]
        print(label,round(median(a),4),round(median(b),4),round((median(b)/median(a)-1)*100,2),[round(100*(y/x-1),1) for x,y in zip(a,b)],flush=True)
