from pathlib import Path
import json
import re
import zipfile

work = Path(__file__).parent
audit = json.loads((work/'followup-current.json').read_text())
data = {r['id']: r for r in json.loads((work.parent/'qst-blue-quest-queue/cn-live-quests.json').read_text())}
routes = {int(k): v for k, v in json.loads((work/'route-index.json').read_text()).items()}
states = {r['id']: r for r in audit['quests']}
current = [int(s) for s in audit['before'].split(';') if s.isdigit()]
tribe_roots = [1218, 1253, 1321, 1375, 1487, 2164, 2255, 2320, 2973, 3036, 3097, 3683,
               3794, 3896, 4545, 4601, 4681, 5193, 5255, 5330]
# Standalone ordinary trials and the related Hildibrand stories.
requested = [3895, 3980, 3981, 4031, 2371, 3167, 4800]
# Feature entry or access quests, rather than the full story after each feature.
other_unlocks = [3672, 4172, 3759, 5187, 3719, 4537, 2096, 2098, 2922, 2941,
                 3602, 3603, 5253, 5312, 5313, 5319, 5006]
ready_direct = []
manual_steps = {'SinglePlayerDuty', 'Duty', 'WaitForManualProgress', 'Craft', 'Gather', 'Fish', 'SwitchClass'}
bundle_path = Path.home()/'.xlcore_cn/pluginConfigs/Questionable/PathData/bundle.zip'
expected_direct = (3672, 4172, 3759, 5187, 3719, 5312, 5313, 5319)
with zipfile.ZipFile(bundle_path) as bundle:
    for i in expected_direct:
        state = states[i]
        route = json.loads(bundle.read(routes[i]['path']))
        steps = [step for sequence in route.get('QuestSequence', []) for step in sequence.get('Steps', [])]
        if not (state['ready'] and state['currentJobAllowed']):
            continue
        if not any(step.get('InteractionType') in manual_steps or step.get('DutyOptions')
                   or re.search(r'\bmanually\b|手动', step.get('Comment',''), flags=re.I) for step in steps):
            ready_direct.append(i)

selected = {}
excluded_tribes = []
missing_routes = []

def usable(i):
    state = states.get(i)
    if state is None or state.get('completed'):
        return False
    if not state['eligible']:
        return False
    if state['requiresCrafter'] and not state['craftLevelEnough']:
        return False
    if state['requiresGatherer'] and not state['gatherLevelEnough']:
        return False
    return state['hasRoute']

def add_chain(i, label):
    if i in selected or states.get(i, {}).get('completed'):
        return
    if not usable(i):
        if not states.get(i, {}).get('hasRoute'):
            missing_routes.append(i)
        return
    predecessors = data[i]['previous']
    # PreviousQuestJoin=2 denotes an alternative. A completed branch satisfies it.
    if data[i]['previousJoin'] == 2 and any(states.get(p, {}).get('completed') for p in predecessors):
        predecessors = []
    for p in predecessors:
        if not states.get(p, {}).get('completed') and p not in current:
            add_chain(p, label)
    selected[i] = label

for i in requested:
    add_chain(i, '任务讨伐')
for i in tribe_roots:
    if states[i]['completed']:
        continue
    if usable(i):
        add_chain(i, '部族日常')
    else:
        excluded_tribes.append(i)
for i in other_unlocks:
    add_chain(i, '其他解锁')

def compatible(i):
    s=states[i]
    return s['currentJobAllowed'] and (s['level'] or 0) <= audit['level']

workable = [i for i in selected if i not in ready_direct and compatible(i)]
battle_later = [i for i in selected if i not in ready_direct and i not in workable and states[i]['currentJobAllowed']]
switch_class = [i for i in selected if not states[i]['currentJobAllowed']]
# Keep the user's existing in-progress first quest immediately after direct unlocks.
front = list(dict.fromkeys([*ready_direct, *current[:1], *workable, *battle_later]))
new = list(dict.fromkeys([*ready_direct, *workable, *battle_later, *switch_class]))
assert all(i in new or i in current or states.get(i,{}).get('completed') for i in requested)
assert not (set(excluded_tribes) & set(new))
plan = {'expected': audit['before'], 'add': new, 'front': front, 'audit': [], 'finish': True}
(work/'followup-apply.json').write_text(json.dumps(plan, ensure_ascii=False, indent=2))
(work/'followup-plan-summary.json').write_text(json.dumps(dict(direct=ready_direct, selection=selected, excluded_tribes=excluded_tribes, switch_class=switch_class, missing_routes=sorted(set(missing_routes))), ensure_ascii=False, indent=2))
print('direct:',[(i,data[i]['name']) for i in ready_direct])
print('add:', len([i for i in new if i not in current]), 'exclude tribes:',[(i,data[i]['name']) for i in excluded_tribes])
for i in new:
    print(i,selected[i],data[i]['name'],states[i]['level'], 'switch' if i in switch_class else '')
print('missing routes:',sorted(set(missing_routes)))
