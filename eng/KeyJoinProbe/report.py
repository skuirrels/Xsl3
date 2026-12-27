import json,sys,statistics as st
from pathlib import Path
rs=list(map(json.loads,Path(sys.argv[1]).read_text().splitlines()))
for name in dict.fromkeys(r['spec'] for r in rs):
 rows=[r for r in rs if r['spec']==name]
 assert len({(r['hash'],r['inputHash'],r['sheetHash']) for r in rows})==1
 for metric in ['ms','alloc']:
  a,b,c=[[st.median(r[metric])/(1048576 if metric=='alloc' else 1) for r in rows if r['version']==v] for v in ['stock' if 'xslt10-' in name else 'saxon','old','candidate']]
  if not len(a)==len(b)==len(c):continue
  print(name,metric,len(a),*[round(st.median(t),4) for t in (a,b,c)],'vs old',round(100*(st.median(c)/st.median(b)-1),2),'wins',sum(x<y for x,y in zip(c,b)), 'paired', [round((x/y-1)*100,1) for x,y in zip(c,b)] if metric=='ms' else '')
