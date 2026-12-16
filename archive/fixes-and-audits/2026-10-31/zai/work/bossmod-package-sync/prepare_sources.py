from pathlib import Path
import json,hashlib,shutil,subprocess,os
base=Path.cwd()
source=base/'work/BossModMovementPatcher'
out=base/'outputs/BossMod移动越界修复_20261102'
scratch=base/'work/bossmod-package-sync'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
files=['Program.cs','MovementPatch.cs','Patcher.csproj','README.md','patch-report.json','Tests/Program.cs','Tests/Tests.csproj','Tests/TEST-RESULTS.txt','Tests/README.txt']
original=out/'修复前备份_20261102_164758/BossMod.Autorotation.dll'
patched=source/'patched/BossMod.Autorotation.dll'
core=base/'outputs/FF14卫月插件整合包_20261031/payload/plugins/BossMod/7.5.7.5/BossMod.dll'
assert sha(original)=='eba43854a718ec5dba0d994eb4a1fdadffe1ae601f73a8d9b2c1045113ccaa90'
assert sha(patched)=='4819776d21a2087d5ccbe338cb384e5297686bcd66b61cbb5e8bf5a08012e8de'
assert sha(core)=='9e475cae562e80edb6982c9b54f8ab8c90e997a202226b156d5e5f08a9a13b97'
for n in files:
 for dest in [out/'Source',scratch/'reproduce-source']:
  p=dest/n;p.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source/n,p)
  assert p.read_bytes()==(source/n).read_bytes()
(out/'plugin').mkdir(exist_ok=True)
shutil.copy2(patched,out/'plugin/BossMod.Autorotation.dll')
source_hashes={n:sha(source/n) for n in files}
(scratch/'source-hashes.json').write_text(json.dumps(source_hashes,indent=2)+'\n')
dotnet_root=base.parents[1]/'2026-10-01/referenced-chatgpt-conversation-this-is-an-2/work/dotnet-sdk'
assert (dotnet_root/'dotnet').exists(),dotnet_root
env=os.environ.copy();env['DOTNET_ROOT']=str(dotnet_root);env['DALAMUD_HOME']='/Users/twiliminal/.xlcore_cn/dalamud/Hooks/15.0.3.8'
reproduced=scratch/'reproduced/BossMod.Autorotation.dll'
run=subprocess.run([str(dotnet_root/'dotnet'),'run','--project',str(scratch/'reproduce-source/Patcher.csproj'),'-c','Release','--',str(original),str(core),str(reproduced)],env=env,text=True,capture_output=True)
(scratch/'source-reproduction-log.txt').write_text(run.stdout+run.stderr)
if run.returncode:raise RuntimeError(run.stdout+run.stderr)
assert sha(reproduced)==sha(patched),(sha(reproduced),sha(patched))
print('Copied 9 portable source/test files. Reproduction output matches installed patch SHA256:',sha(reproduced))
print(run.stdout)
