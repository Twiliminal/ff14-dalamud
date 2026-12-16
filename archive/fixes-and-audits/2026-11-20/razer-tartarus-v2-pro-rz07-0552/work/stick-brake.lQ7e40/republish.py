from pathlib import Path
import subprocess, json,os,time
os.environ['OJD_RUN_REPOSITORY_CLI']='1'
cli='/Applications/RAZER驱动.app/Contents/Helpers/ojd'
def call(*cmd,timeout=4):
 return json.loads(subprocess.check_output([cli,'--json','--no-input','--no-color','--timeout',str(timeout),*cmd],timeout=timeout+5))
def check():
 stat=call('status')
 assert len(stat['controllers'])==1 and stat['controllers']==json.load(open('status-before.json'))['controllers']
 if stat['virtualDevice']['published']:return False
 current=call('controller','show','1532:02eb')
 assert current['session']=='Active' and current['publication']['reason']=='NoInputYet' and current['ownership']['physical']=='ExclusiveRawUSB'
 assert current['publication']['target']=='GameControllerCompatible' and current['inputHealth']['state'] in ('Healthy','AwaitingInput')
 assert subprocess.check_output(['ps','-p','31297','-o','comm='],text=True).strip().endswith('ffxiv_dx11.exe')
 assert call('profile','show','Tartarus FF14 左摇杆')==json.load(open('after.json'))
 return True
if check() and subprocess.check_output(['python3','wine-read.py'],text=True).strip().endswith('missing') and check():
 try:print('Stop OJD',call('service','stop',timeout=5)['state'],flush=True)
 finally:print('Start OJD',call('service','start',timeout=9)['state'],flush=True)
 time.sleep(2)
print(call('status')['virtualDevice'])
