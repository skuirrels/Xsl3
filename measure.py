from pathlib import Path
import json,os,sys,subprocess,statistics,hashlib,importlib.util,shutil
root=Path.cwd()
b=root/'baseline-source'
control=importlib.util.spec_from_file_location('benchmark',b/'eng/streaming-benchmark.py')
controller=importlib.util.module_from_spec(control)
control.loader.exec_module(controller)
dest=Path(sys.argv[1]);dest.mkdir(parents=True)
consumer=b/'bench/Xsl3.Benchmarks/bin/Release/net10.0'
candidate=Path(sys.argv[2]).resolve()
engine=dest/'candidate'
shutil.copytree(consumer,engine)
for f in ['Xsl3.dll','Xsl3.pdb']:
 shutil.copy(candidate/f,engine/f)
assert controller.file_sha256(consumer/'Xsl3.Benchmarks.dll')==controller.file_sha256(engine/'Xsl3.Benchmarks.dll')
env=controller.child_environment(2**32)
env.pop('XSL3_STREAM_STRICT',None)
def runpath(folder):return ['dotnet',str(folder/'Xsl3.Benchmarks.dll')]
j=dict(runtime=json.loads(subprocess.check_output(runpath(engine)+['streaming-info'],env=env)),baseline=controller.file_sha256(consumer/'Xsl3.dll'),candidate=controller.file_sha256(engine/'Xsl3.dll'),consumer=controller.file_sha256(engine/'Xsl3.Benchmarks.dll'),complete=False,trials=[])
assert j['runtime']==json.loads(subprocess.check_output(runpath(consumer)+['streaming-info'],env=env))
print(j,flush=True)
fp={}
sizes=[1000,10000,50000,99999,100000,100001,250000,1000000,5000000]
for w in ['fork','identity']:
 variants=['release','automatic','tree','stream'] if w=='fork' else ['release','automatic']
 rounds=int(sys.argv[3]) if len(sys.argv)>3 else (8 if w=='fork' else 4)
 for i in range(rounds):
  order=variants[i%len(variants):]+variants[:i%len(variants)]
  if i>=len(variants):order=order[::-1]
  for pos,v in enumerate(order):
   mode='tree' if v=='tree' else 'stream'
   env['FORCE_PATH']='1' if v in ['tree','stream'] else '0'
   cmd=runpath(consumer if v=='release' else engine)+['streaming-child',w,mode,'1000','0']
   results=iter(subprocess.check_output(cmd,env=env,timeout=150).splitlines())
   times=[]
   for size in sizes:
    measurements=[]
    for rep in range(9 if size<=250000 else 3):
     t=json.loads(next(results))
     assert controller._gate.valid_measurement(t,w,mode,size,0,False) and t['AvailableManagedBytes']==2**32 and t['TransformAllocatedBytes']>0
     assert fp.setdefault((w,size),(t['Records'],t['Outputs']))==(t['Records'],t['Outputs'])
     measurements.append([t['ElapsedMs'],t['TransformAllocatedBytes'],t['FirstOutputMs'],t['InputBytesAtFirstOutput']])
    times.append(round(statistics.median(a[0] for a in measurements),3))
    j['trials'].append(dict(workload=w,variant=v,order=pos+1,block=i+1,size=size,values=measurements,records=t['Records'],outputs=t['Outputs']))
   assert next(results,None)==None
   print(w,i+1,v,times,flush=True)
   (dest/'paired.json').write_text(json.dumps(j))
j['complete']=True
(dest/'paired.json').write_text(json.dumps(j))
