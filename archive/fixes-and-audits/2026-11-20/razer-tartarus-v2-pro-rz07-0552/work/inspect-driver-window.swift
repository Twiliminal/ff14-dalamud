import AppKit
import ApplicationServices
import CoreGraphics

let driverID = "local.tartarus.v2pro.arrows"
if let driver = NSRunningApplication.runningApplications(withBundleIdentifier: driverID).first {
    print("Released app pid: \(driver.processIdentifier)")
    if let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] {
        for window in windows where (window[kCGWindowOwnerPID as String] as? Int32) == driver.processIdentifier
            && (window[kCGWindowLayer as String] as? Int) == 0 {
            let number = window[kCGWindowNumber as String] ?? "?"
            let title = window[kCGWindowName as String] ?? ""
            let bounds = window[kCGWindowBounds as String] ?? ""
            print("driver-window \(number) \(title) \(bounds)")
        }
    }
}
print("Screen capture authorized: \(CGPreflightScreenCaptureAccess())")
if AXIsProcessTrusted(), let dock = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.dock").first {
    func info(_ node: AXUIElement, _ name: String) -> CFTypeRef? {
        var result: CFTypeRef?
        return AXUIElementCopyAttributeValue(node, name as CFString, &result) == .success ? result : nil
    }
    func scan(_ element: AXUIElement, depth: Int) {
        guard depth < 4 else { return }
        let label = info(element, kAXTitleAttribute) as? String
        if let label, label == "RAZER驱动" || label == "Tartarus 方向键" {
            print("Visible Dock tile: \(label)")
        }
        if let children = info(element, kAXChildrenAttribute) as? [AXUIElement] {
            for child in children { scan(child, depth: depth + 1) }
        }
    }
    scan(AXUIElementCreateApplication(dock.processIdentifier), depth: 0)
}
