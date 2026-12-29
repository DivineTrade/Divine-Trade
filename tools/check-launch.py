"""Offline starter checks using the existing normalized evaluator, never Trade."""
import json
from pathlib import Path
import re
import runpy

root = Path(__file__).resolve().parents[1]
api = runpy.run_path(str(root/'tools/check-community-rules.py'))
load = api['load']
pack = load(root/'data/community-rules.json')
rules = pack['rules']
guides = {g['id']:g for g in pack['strategies']}
profiles = {p['id'] for p in load(root/'data/creators.json')}
seen = {}
for r in rules:
    if r.get('creatorId') and r['creatorId'] not in profiles:
        raise ValueError(r['id'])
    ids = r.get('strategyIds',[]) + ([r['strategyId']] if r.get('strategyId') else [])
    if set(ids)-guides.keys() or len(set(ids))!=len(ids):
        raise ValueError(r['id'])
    key=json.dumps(r['when'],sort_keys=True)
    if key in seen:
        print('Same condition:',seen[key],r['id'])
    seen[key]=r['id']
for g in guides.values():
    if g.get('creatorId') and g['creatorId'] not in profiles:
        raise ValueError(g['id'])
fixtures = root/'fixtures/normalized'
# Historical expected IDs and activation flags refer to the December starter.
# The current bundle is validated separately and exercised in the .NET tests.
historical=load(fixtures/'starter-2026.12.21.3.json')
# Preserve the historical observations. Apply only the reviewed activation changes.
changes = {
    'forgemark-il35':['low-magic-gloves-upgrade'],
    'boots35':['magic-boots-ms35'],
    'wand-general':['magic-wands-high-skills'],
    'wand-typed':['magic-wands-high-skills'],
    'wand-combo-candidate':['magic-wands-high-skills','magic-wand-spell-combo'],
    'bow-t1':['magic-bow-phys-t1'],
    'helmet-minion':['magic-helmets-minions2'],
    'tradecase-r1':['rare-boots-movement-fire'],
    'tradecase-r6':['rare-staff-spell-lightning-cast','sniping-staff-caster'],
    'amulet-spirit-or':['magic-amulet-skills-support'],
    'amulet-life-or':['magic-amulet-skills-support']
}
cases=load(fixtures/'community-rules-v0.2.json')
for case in cases:
    if case['id'] in changes:
        case['expected']=changes.pop(case['id'])
if changes:
    raise ValueError(changes)
cases+=load(fixtures/'unique-rules-v0.7.json')
print('Normalized starter checks:',api['run_fixtures'](historical,cases))
# Project the four specific lines of the supplied fixture without emulating the app parser.
raw=(root/'fixtures/celestial-invocation.txt').read_text(encoding='utf-8-sig')
mods=[]
for line in raw.splitlines():
    m=re.search(r'(\d+)\(\d+-\d+\)%',line)
    if m:
        mods.append(dict(stat=line[:m.start()]+'#%'+line[m.end():],value=int(m[1])))
item=dict(itemClass='Tablet',baseType=raw.splitlines()[3],rarity='Rare',states=[],
          tabletUses=int(re.search(r'(\d+) uses remaining',raw)[1]),mods=mods,modsComplete=True)
focus='abyss-depths-three'
if len(mods)!=4 or item['tabletUses']!=10:
    raise ValueError('Demo fixture changed')
variants=[('original',{},[focus]),('nine',dict(tabletUses=9),[]),
          ('two',dict(mods=mods[:3]),[]),('no-depths',dict(mods=mods[:2]+mods[3:]),[])]
pack={**pack,'rules':[r for r in rules if r['id']==focus]}
print('Abyss checks:',api['run_fixtures'](pack,[dict(id=k,item={**item,**v},expected=e) for k,v,e in variants]))
