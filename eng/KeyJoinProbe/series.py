import json,subprocess,sys
from pathlib import Path
root=Path(sys.argv[1])
def invoke(p,s):
 p.stdin.write(s+'\n');p.stdin.flush()
 x=p.stdout.readline().strip()
 assert x
 return x
versions=['stock' if 'xslt10-' in sys.argv[3] else 'saxon','old','candidate']
ps=[subprocess.Popen(['dotnet',root/('old' if v in ('saxon','stock') else v)/'Compare.dll',v,"worker",str(Path(__file__).parent),sys.argv[2]],stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True) for v in versions]
try:
 for spec in sys.argv[3:]:
  hashes={invoke(p,spec) for p in ps}
  assert len(hashes)==1
  for i,order in enumerate(['012','210','120','021','201','102']*(int(sys.argv[2])//6)):
   for c in order:
    data=invoke(ps[int(c)],'next')
    r=json.loads(data)
    assert r['version']==versions[int(c)] and r['spec']==spec and r['round']==i and r['hash'] in hashes
    print(data,flush=True)
  for p in ps:assert p.stdout.readline().strip() in hashes
finally:
 for p in ps:p.stdin.close()
 for p in ps:assert p.wait()==0
