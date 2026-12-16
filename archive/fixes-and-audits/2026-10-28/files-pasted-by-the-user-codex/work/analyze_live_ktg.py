from pathlib import Path
import json,collections
folder=Path('/Users/twiliminal/.xlcore_cn/pluginConfigs/KeyboundAuto/exports')
records={}
for p in sorted(folder.glob('*.json')):
 for r in json.loads(p.read_text())['Records']:
  data=r.get('Data',{})
  if isinstance(data,dict) and 'KTG' in str(data.get('Addon','')).upper():
   records[(r['Time'],r['Kind'],data['Addon'])]=r
rows=sorted(records.values(),key=lambda r:r['Time'])
Path('work/live-ktg-timeline.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2))
for addon in ['KTGEWord','KTGInput','_KTGWave','_KTGGameover','KTGResult','KTGHudTodo','KTGHudScore','KTGEnemyCastBar']:
 rs=[r for r in rows if r['Data']['Addon']==addon]
 print('\nADDON',addon,'records',len(rs),'events',dict(collections.Counter(r['Kind'] for r in rs)))
 snapshots=[r['Data'] for r in rs if r['Kind']=='ui-change']
 print('errors',dict(collections.Counter(s.get('Error') for s in snapshots)),'truncated',sum(s.get('Truncated',False) for s in snapshots),'generations',sorted(set(s['Generation'] for s in snapshots)))
 texts=collections.defaultdict(list);values=collections.defaultdict(list)
 for s in snapshots:
  for t in s['Texts']:
   v=(t['Visible'],t['PlainText'],t['Text'])
   if v not in texts[t['Path']]:texts[t['Path']].append(v)
  for v in s['Values']:
   x=(v['Type'],v.get('Text'),v.get('Integer'))
   if x not in values[v['Index']]:values[v['Index']].append(x)
 for path,items in texts.items():
  print('TEXT',path,'count',len(items),'values',items[:18],('... LAST '+str(items[-4:])) if len(items)>18 else '')
 for i,items in values.items():print('VALUE',i,'unique',len(items),items[:20])
