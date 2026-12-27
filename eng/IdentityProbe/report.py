import json,sys,statistics as st
rows=list(map(json.loads,open(sys.argv[1])))
for spec in dict.fromkeys(r['spec'] for r in rows):
 rs=[r for r in rows if r['spec']==spec]
 assert len({r['hash'] for r in rs})==1 and len(rs)==18
 print(spec, rs[0]['hash'])
 for key in ['ms','alloc']:
  a,b,c=[[st.median(r[key]) for r in rs if r['version']==n] for n in ['stock','old','candidate']]
  if not len(a)==len(b)==len(c):continue
  print(spec,key,*[round(st.median(g),4) for g in (a,b,c)],*[round((st.median(c)/st.median(g)-1)*100,2) for g in (a,b)],'paired % vs stock,old',*[round(st.median([(x/y-1)*100 for x,y in zip(c,g)]),2) for g in (a,b)],'wins',*[sum(x<y for x,y in zip(c,g)) for g in (a,b)],'of',len(a))
