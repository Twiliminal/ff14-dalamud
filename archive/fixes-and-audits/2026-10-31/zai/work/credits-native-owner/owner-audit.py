from pathlib import Path
import struct,json
p=Path('/Users/twiliminal/ff14/game/ffxiv_dx11.exe')
b=p.read_bytes();pe=struct.unpack_from('<I',b,0x3c)[0];n=struct.unpack_from('<H',b,pe+6)[0];op=struct.unpack_from('<H',b,pe+20)[0];base=struct.unpack_from('<Q',b,pe+48)[0];secs=[]
for i in range(n):
 name,vs,va,rs,rp=struct.unpack_from('<8sIIII',b,pe+24+op+40*i);secs.append((name.rstrip(b'\0').decode(),va,vs,rp,rs))
def off(va):
 r=va-base;s=next(s for s in secs if s[1]<=r<s[1]+max(s[2],s[4]));delta=r-s[1]
 if delta>=s[4]: raise ValueError('Uninitialized virtual data has no filebytes')
 return s[3]+delta
v=0x142208120
assert struct.unpack_from('<Q',b,off(v)+43*8)[0]==0x141137cc0
assert struct.unpack_from('<Q',b,off(v)+46*8)[0]==0x141137f40
assert b[off(0x141137f46):off(0x141137f46)+3]==bytes.fromhex('488d15')
rel=struct.unpack_from('<i',b,off(0x141137f46)+3)[0];nameva=0x141137f46+7+rel
name=b[off(nameva):off(nameva)+32].split(b'\0')[0].decode()
assert name=='CreditStaff'
report={'source':'Read-only exact installed CN executable static analysis; no international address inference',
 'image_base':hex(base),'fault_va':'0x141137e52','fault_instruction':'48 8b 47 40 : mov rax,[rdi+0x40]',
 'fault_original_update_start':'0x141137cc0','unwind_chain':['0x141137da2','0x141137ce9','0x141137cc0'],
 'vtable':'0x142208120','update_virtual_slot':43,'load_uld_resource_virtual_slot':46,
 'load_uld_resource_function':'0x141137f40','load_uld_name_lea_instruction':'0x141137f46','uld_resource_name_pointer':hex(nameva),'uld_resource_name':name,
 'conclusion':'The original game Update which crashed is the CreditStaff staff-credits UI resource implementation.',
 'limit':'Confirms staff-credit UI ownership, not sole responsibility of a particular plugin. Credits-parent teardown before staff-child update is a plausible unsafe path, requiring mitigation/retest.'}
Path('work/credits-native-owner/report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(report,ensure_ascii=False,indent=2))
