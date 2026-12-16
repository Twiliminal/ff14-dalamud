"""Policy generator only. Does not execute Wine or a game."""
import json
from pathlib import Path


def policy_text(test_root, ipc_root, user_home):
    q = lambda p: json.dumps(str(Path(p).resolve()))
    return '''(version 1)
; Keep native graphics, WindowServer and ordinary system operations available.
; Narrow the process hierarchy's filesystem and network capabilities below.
(allow default)
(deny network-outbound (remote ip "*:*"))
(deny network-inbound (local ip "*:*"))
(deny network-bind (local ip "*:*"))
; DNS lookups must not delegate queries to an unsandboxed system service.
(deny mach-lookup (global-name "com.apple.mDNSResponder"))
(deny network-outbound
    (remote unix-socket (literal "/var/run/mDNSResponder"))
    (remote unix-socket (literal "/private/var/run/mDNSResponder")))
(deny mach-lookup
    (global-name "com.apple.nsurlsessiond")
    (global-name "com.apple.networkd")
    (global-name "com.apple.cfnetwork.cfnetworkagent"))
(deny file-read* (literal "/etc/resolv.conf") (literal "/private/etc/resolv.conf"))
(deny process-exec
    (literal "/usr/bin/open")
    (literal "/usr/bin/osascript")
    (subpath "/Applications/Safari.app")
    (subpath "/Applications/Google Chrome.app")
    (subpath "/Applications/Firefox.app"))
; Wine AF_UNIX IPC is allowed; its only writable socket path is the clone's
; dedicated server directory or a path under the private test root.
(deny file-write*
    (require-all
        (require-not (subpath %s))
        (require-not (subpath %s))))
; Do not read the original account/config/cache trees, even through Z:.
(deny file-read*
    (require-all
        (subpath %s)
        (require-not (subpath %s))))
''' % (q(test_root), q(ipc_root), q(user_home), q(test_root))
