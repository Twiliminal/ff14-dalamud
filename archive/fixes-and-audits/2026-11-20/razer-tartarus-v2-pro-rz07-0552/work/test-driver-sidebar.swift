import AppKit
import ApplicationServices
import Darwin

func attribute<T>(_ element: AXUIElement, _ name: String, as type: T.Type) -> T? {
    var value: CFTypeRef?
    guard AXUIElementCopyAttributeValue(element, name as CFString, &value) == .success else { return nil }
    return value as? T
}

func allElements(_ element: AXUIElement, depth: Int = 0) -> [AXUIElement] {
    guard depth < 14 else { return [] }
    return [element] + (attribute(element, kAXChildrenAttribute, as: [AXUIElement].self) ?? []).flatMap {
        allElements($0, depth: depth + 1)
    }
}

func words(_ element: AXUIElement) -> [String] {
    [kAXTitleAttribute, kAXDescriptionAttribute, kAXValueAttribute]
        .compactMap { attribute(element, $0, as: String.self) }
        .filter { !$0.isEmpty }
}

func sidebarButton(_ window: AXUIElement, _ label: String) -> AXUIElement? {
    allElements(window).first {
        attribute($0, kAXRoleAttribute, as: String.self) == kAXButtonRole && words($0).contains(label)
    }
}

guard AXIsProcessTrusted(),
      let driver = NSRunningApplication.runningApplications(withBundleIdentifier: "local.tartarus.v2pro.arrows").first,
      let windows = attribute(AXUIElementCreateApplication(driver.processIdentifier), kAXWindowsAttribute, as: [AXUIElement].self),
      let window = windows.first(where: { attribute($0, kAXTitleAttribute, as: String.self) == "RAZER驱动" }) else {
    exit(2)
}
if CommandLine.arguments.contains("--close-window") {
    guard let button = attribute(window, kAXCloseButtonAttribute, as: AXUIElement.self),
          AXUIElementPerformAction(button, kAXPressAction as CFString) == .success else { exit(5) }
    let deadline = Date().addingTimeInterval(1.3)
    repeat {
        let visible = attribute(AXUIElementCreateApplication(driver.processIdentifier), kAXWindowsAttribute, as: [AXUIElement].self) ?? []
        if visible.isEmpty && !driver.isTerminated {
            print("Native close hid the window; background driver still running.")
            exit(0)
        }
        Thread.sleep(forTimeInterval: 0.05)
    } while Date() < deadline
    exit(6)
}
if CommandLine.arguments.contains("--observe") {
    print(allElements(window).filter { attribute($0, kAXRoleAttribute, as: String.self) == kAXButtonRole }.flatMap(words).joined(separator: "\n"))
    exit(0)
}

let cases: [(label: String, marker: String)] = [
    ("Tartarus V2 Pro 主键", "主键 01"),
    ("Tartarus V2 Pro 侧键与按压", "摇杆按压"),
    ("Tartarus V2 Pro 灯光", "刷新亮度"),
    ("Naga V2 HyperSpeed Mac 改键", "拇指键 1"),
    ("Naga V2 HyperSpeed 滚轮倾斜", "启用滚轮倾斜快捷键"),
    ("Naga V2 HyperSpeed 性能", "水平 DPI"),
    ("Naga V2 HyperSpeed 板载配置", "读取板载配置"),
    ("常规", "登录 Mac 时启动"),
    ("Tartarus V2 Pro 摇杆", "虚拟 Xbox 手柄已就绪"),
]
for test in cases {
    guard let button = sidebarButton(window, test.label),
          AXUIElementPerformAction(button, kAXPressAction as CFString) == .success else {
        print("No accessible button: \(test.label)")
        exit(3)
    }
    let deadline = Date().addingTimeInterval(1.2)
    var found = false
    repeat {
        let content = allElements(window).flatMap(words)
        found = content.contains { $0.contains(test.marker) }
        if !found { Thread.sleep(forTimeInterval: 0.04) }
    } while !found && Date() < deadline
    print("\(test.label): \(found ? "visible" : "not found")")
    if !found { exit(4) }
}
