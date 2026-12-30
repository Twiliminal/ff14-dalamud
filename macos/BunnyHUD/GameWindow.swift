import AppKit

enum GameWindow {
    static func area() -> CGRect? {
        let screens = NSScreen.screens
        guard let first = screens.first,
              let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements],
                                                    kCGNullWindowID) as? [[String: Any]] else { return nil }
        var largest: CGRect?
        for window in list {
            guard window[kCGWindowLayer as String] as? Int == 0,
                  let frame = window[kCGWindowBounds as String] as? NSDictionary,
                  let cg = CGRect(dictionaryRepresentation: frame as CFDictionary),
                  cg.width >= 640, cg.height >= 360,
                  let pid = window[kCGWindowOwnerPID as String] as? pid_t,
                  isFFXIV(pid),
                  let area = HUDLayout.gameArea(cg: cg, primaryTop: first.frame.maxY,
                                                displays: screens.map({ $0.visibleFrame })) else { continue }
            if largest == nil || area.width * area.height > largest!.width * largest!.height {
                largest = area
            }
        }
        return largest
    }

    // Wine reports "wine64" as the owner. The process name distinguishes the
    // game from other Wine windows without reading titles, screen pixels or args.
    private static func isFFXIV(_ pid: pid_t) -> Bool {
        var name = [CChar](repeating: 0, count: 128)
        guard proc_name(pid, &name, UInt32(name.count)) > 0 else { return false }
        return ["ffxiv_dx11.exe", "ffxiv.exe"].contains(String(cString: name).lowercased())
    }
}
