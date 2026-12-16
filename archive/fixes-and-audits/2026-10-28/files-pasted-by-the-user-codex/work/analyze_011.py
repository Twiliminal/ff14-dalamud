from pathlib import Path
import json,collections
files=sorted(Path('/Users/twiliminal/.xlcore_cn/pluginConfigs/KeyboundAuto/exports').glob('keybound-20261028-15*.json'))
allrows={}
for f in files:
 d=json.loads(f.read_text())
 print('\nEXPORT',f.name,'State',d['Snapshot'].get('State'),'target',d['Snapshot'].get('Target'),'calib',d['Snapshot'].get('CalibrationStatus'))
 for r in d['Records']:
  data=r.get('Data',{})
  if isinstance(data,dict) and 'KTG' in str(data.get('Addon','')).upper():allrows[(r['Time'],r['Kind'],data['Addon'])]=r
 for s in d['Snapshot'].get('Addons',[]):
  if s['Addon'] in ('KTGEWord','KTGInput'):
   print('CURRENT',s['Addon'],'at',s['ObservedAt'],'gen',s['Generation'],'metrics',s.get('Metrics'),'visible',s['Visible'])
   print('visibleTexts',[(t['Path'],t['Text'],t['PlainText']) for t in s['Texts'] if t['Visible'] and t['Text']])
rows=sorted(allrows.values(),key=lambda r:r['Time'])
Path('work/live-011-timeline.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2))
for name in ('KTGEWord','KTGInput'):
 print('\nTIMELINE',name)
 for r in rows:
  s=r['Data']
  if s['Addon']!=name:continue
  if r['Kind']=='ui-change':
   print(r['Time'],'UI',s['Generation'],s['Visible'],'texts',[(t['Path'],t['Text'],t['PlainText']) for t in s['Texts'] if t['Visible'] and t['Text']],'vals',[(v['Index'],v['Type'],v.get('Integer'),v.get('Text'),v.get('Number')) for v in s['Values']])
  else:print(r['Time'],r['Kind'],json.dumps(s,ensure_ascii=False))
print('\nEVENTS sources')
for name in ('KTGHudLog','KTGHudGaugeHp'):
 rs=[r for r in rows if r['Data']['Addon']==name and r['Kind']=='addon-event']
 print(name,len(rs),collections.Counter(r['Data'].get('Event') for r in rs))
 for r in rs[:2]+rs[-2:]:print(r['Time'],json.dumps(r['Data'],ensure_ascii=False))
