from pathlib import Path
from statistics import median
import json,os,subprocess,sys,hashlib
folder=Path(sys.argv[1]).resolve()
phase=sys.argv[2]
variant=sys.argv[3]
env=os.environ.copy()
for key in ['DOTNET_TieredCompilation','DOTNET_TieredPGO','COMPlus_TieredPGO','COMPlus_TieredCompilation','XSL3_STREAM_STRICT']:
    env.pop(key,None)
sheets=Path('bench/corpus/xslt30/micro')
targets=['strings','json','maps','fold-left']
cases=[(sheet,22000,'reader',5,10) for sheet in targets] if phase=='screen' else (
    [(sheet,44000,'reader',7,16) for sheet in targets] +
    [(sheet,44000,'parsed',5,16) for sheet in targets] +
    [(sheet,2200,'reader',31,180) for sheet in targets] +
    [(sheet,22000,'reader',7,16) for sheet in ['sorting','identity','regex','keys']])
for workload,n,mode,reps,warmup in cases:
    input_file=folder/f'orders-{n}.xml'
    print(workload,n,mode,hashlib.sha256(input_file.read_bytes()).hexdigest(),flush=True)
    cohorts={'strings':['base','translate'], 'json':['base','maps','fold','entry'], 'maps':['base','maps','fold','entry'], 'fold-left':['base','maps','fold']}[workload] if phase=='screen' else ['base',variant]
    results={name:[] for name in cohorts}
    for i in range(2 if phase=='screen' else 4):
        for name in cohorts[::1 if i%2==0 else -1]:
            dll=folder/name/'PerfProbe.dll'
            out=subprocess.check_output(['dotnet',str(dll),'bench',str(input_file),str(sheets/(workload+'.xsl')),mode,str(reps),str(warmup)],env=env,text=True)
            results[name].append(json.loads(out))
    rows=sum(results.values(),[])
    assert len({r['fingerprint'] for r in rows})==1 and len({r['runtime'] for r in rows})==1
    print(rows[0]['runtime'],rows[0]['fingerprint'],flush=True)
    for name,group in results.items():
        times=[median(r['time']) for r in group]
        mib=median(median(r['allocated']) for r in group)/2**20
        if name=='base': baseline=times
        print(name,round(median(times),3),[round(t,3) for t in times],round(mib,3),'MiB', [round(100*(b/a-1),2) for a,b in zip(baseline,times)],flush=True)
    (folder/f'{phase}-{workload}-{n}-{mode}.json').write_text(json.dumps(results,indent=2))
