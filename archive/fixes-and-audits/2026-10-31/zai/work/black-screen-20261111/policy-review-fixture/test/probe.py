import socket,errno,json,os,threading
from pathlib import Path
root=Path(__file__).parent
source=root.parent/'source-marker.txt'
results={}
def check(name,fn):
 try:fn();results[name]={'allowed':True}
 except OSError as e:results[name]={'allowed':False,'errno':e.errno,'eperm':e.errno==errno.EPERM}
def tcp(family,host):
 with socket.socket(family,socket.SOCK_STREAM) as s:s.settimeout(1);s.connect((host,9))
def udp(family,host):
 with socket.socket(family,socket.SOCK_DGRAM) as s:s.settimeout(1);s.sendto(b'policy-probe',(host,9))
for label,family,host in [('v4_loopback',socket.AF_INET,'127.0.0.1'),('v4_documentation_address',socket.AF_INET,'192.0.2.1'),('v6_loopback',socket.AF_INET6,'::1'),('v6_documentation_address',socket.AF_INET6,'2001:db8::1')]:
 check(label+'_tcp',lambda family=family,host=host:tcp(family,host))
 check(label+'_udp',lambda family=family,host=host:udp(family,host))
def open_only(path,flags):
 fd=os.open(path,flags);os.close(fd)
check('source_direct_read',lambda:open_only(source,os.O_RDONLY))
check('source_direct_write_open_no_bytes_written',lambda:open_only(source,os.O_WRONLY))
check('source_symlink_read',lambda:open_only(root/'outside-link',os.O_RDONLY))
check('source_symlink_write_open_no_bytes_written',lambda:open_only(root/'outside-link',os.O_WRONLY))
check('testroot_write',lambda:(root/'write-allowed.txt').write_text('fixture'))
path=str(root/'ipc'/'echo.sock');server=socket.socket(socket.AF_UNIX,socket.SOCK_STREAM);server.settimeout(2);server.bind(path);server.listen(1)
def echo():
 conn,_=server.accept()
 with conn:conn.sendall(conn.recv(1))
t=threading.Thread(target=echo);t.start()
with socket.socket(socket.AF_UNIX,socket.SOCK_STREAM) as c:c.settimeout(2);c.connect(path);c.sendall(b'x');results['dedicated_unix_echo']={'passed':c.recv(1)==b'x'}
t.join(2);server.close();os.unlink(path)
print(json.dumps(results))
