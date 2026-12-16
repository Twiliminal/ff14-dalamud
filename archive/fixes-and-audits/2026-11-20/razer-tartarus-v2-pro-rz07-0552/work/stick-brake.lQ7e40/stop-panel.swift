import AppKit
let pid:Int32 = 845
guard let panel = NSRunningApplication(processIdentifier: pid),
    panel.bundleIdentifier == "local.tartarus.v2pro.arrows", !panel.isActive,
    panel.bundleURL?.path == "/Applications/RAZER驱动.app",
    let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements],0) as? [[String:Any]],
    !windows.contains(where: { ($0["kCGWindowOwnerPID"] as? Int) == Int(pid) && ($0["kCGWindowLayer"] as? Int) == 0 }),
    panel.terminate() else { exit(1) }
