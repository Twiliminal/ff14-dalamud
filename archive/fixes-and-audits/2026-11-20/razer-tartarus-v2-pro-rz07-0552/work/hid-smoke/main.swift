import Foundation
print(TartarusHID.inventory())
let session = HIDSession(mode: .monitor(rawReports: true)) { print($0) }
try session.start()
CFRunLoopRunInMode(.defaultMode, 3, false)
session.stop()
