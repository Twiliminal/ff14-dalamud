from pathlib import Path
import os,shutil,subprocess,sys,time, tempfile
def run(*args):subprocess.run([str(a) for a in args],check=True)
def alive(pid,stem):
    return subprocess.run(['ps','-p',str(pid),'-o','comm='],text=True,capture_output=True).stdout.strip().endswith(stem)
p=Path('/Applications/RAZER驱动.app')
src=Path.cwd()/p.name
backup=Path('backup')/p.name
assert alive(31297,'ffxiv_dx11.exe') and alive(1212,'/OpenJoystickDriver.app/Contents/MacOS/OpenJoystickDriver')
assert alive(845,str(p)+'/Contents/MacOS/TartarusApp')
run('diff','-qr',backup,p)
run('diff','-qr',src/'Contents/Helpers',p/'Contents/Helpers')
run('codesign','--verify','--deep','--strict',src)
run('./Check')
paths=['Resources/FF14QuickStop.ojdprofile.plist','Info.plist','MacOS/TartarusApp','_CodeSignature/CodeResources']
def copy(root,tmp):
    for idx,name in enumerate(paths):
        f=root/'Contents'/name
        out=p/'Contents'/name
        if f.is_file():
            stage=tmp/str(idx)
            shutil.copy2(f,stage)
            os.replace(stage,out)
        elif name==paths[0] and out.exists() and out.read_bytes()==(src/'Contents'/name).read_bytes():
            out.unlink()
    run('codesign','--verify','--deep','--strict',p)
with tempfile.TemporaryDirectory(prefix='.tartarus-panel-',dir=p.parent) as directory:
    run('./stop-panel')
    for _ in range(80):
        if not alive(845,'TartarusApp'):break
        time.sleep(.1)
    assert not alive(845,'TartarusApp')
    try:
        copy(src,Path(directory))
        run('diff','-qr',src,p)
    except Exception:
        copy(backup,Path(directory))
        raise
    finally:
        run('open','-g',p,'--args','--background')
    time.sleep(2)
    assert alive(31297,'ffxiv_dx11.exe') and alive(1212,'/OpenJoystickDriver.app/Contents/MacOS/OpenJoystickDriver')
    run('./Check')
