import os,sys,subprocess,json
from pathlib import Path
root=Path(sys.argv[1])
cases=sys.argv[2:]
for i,order in enumerate(['012','210','120','021','201','102']):
 for idx in order:
  version=['stock','old','candidate'][int(idx)]
  path=root/('old' if version=='stock' else version)/'Probe.dll'
  data=subprocess.check_output(['dotnet',path,version,str(i),*(cases[::-1] if i%2 else cases)],text=True)
  for line in data.splitlines():
   x=json.loads(line)
   assert x['version']==version and x['round']==i
   print(line,flush=True)
