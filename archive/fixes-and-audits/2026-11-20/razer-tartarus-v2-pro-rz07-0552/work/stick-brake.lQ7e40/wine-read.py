from pathlib import Path
import re,os,subprocess,sys
base=Path.home()/'.xlcore_cn'
def comm(pid):return subprocess.check_output(['ps','-p',str(pid),'-o','comm='],text=True).strip()
assert comm(31297).endswith('ffxiv_dx11.exe')
server=Path(comm(31221)).resolve()
assert server==(base/"compatibilitytool/beta/wine/bin/wineserver").resolve(),server
def options(pid):
  server_env=subprocess.check_output(['ps','eww','-p',str(pid)],text=True)
  return dict(re.findall(r'(?:^|\s)(WINEPREFIX|WINEMSYNC|WINEESYNC|WINEFSYNC|WINEARCH)=([^\s]+)',server_env))
allowed=options(31221)
assert Path(allowed['WINEPREFIX']).resolve()==(base/'wineprefix').resolve()
env={'HOME':str(Path.home()),'LANG':'en_US','WINEDEBUG':'-all','DOTNET_ROLL_FORWARD':'LatestPatch',**allowed}
def win(path):return "Z:"+str(path).replace("/","\\")
dll=(Path.cwd().parent/'stick-release-check.FQHLvX/wine-axis/bin/reader/TartarusWineProbe.dll' if '--axes' in sys.argv else Path('/Applications/RAZER驱动.app/Contents/Resources/WineControllerProbe/TartarusWineProbe.dll'))
assert dll.is_file()
p=subprocess.run([str(server.parent/'wine64'),win(base/'runtime/dotnet.exe'),win(dll)],env=env,timeout=51)
sys.exit(p.returncode)
