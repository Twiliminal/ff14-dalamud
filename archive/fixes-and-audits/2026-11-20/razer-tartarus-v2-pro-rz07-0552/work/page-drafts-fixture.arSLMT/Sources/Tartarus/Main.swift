import CoreGraphics
import Foundation
import TartarusCore
import TartarusHID
import TartarusRuntime

@main
enum TartarusCLI {
    static let keyboardSource = HIDSource(interfaceNumber: 2, usagePage: 1, usage: 6)

    static func main() {
        setlinebuf(stdout)
        do {
            try command(Array(CommandLine.arguments.dropFirst()))
        } catch {
            let message: String
            if case DecodingError.dataCorrupted(let context) = error {
                message = context.debugDescription
            } else {
                message = error.localizedDescription
            }
            FileHandle.standardError.write(Data(("错误  " + message + "\n").utf8))
            exit(1)
        }
    }

    static func command(_ args: [String]) throws {
        switch args.first {
        case nil, "help", "--help", "-h":
            print("""
            Tartarus V2 Pro · macOS · RZ07-0552
              scan                              枚举 USB 接口、端点和 HID 集合
              capture [--raw] [--seconds N]     记录目标设备的输入
                [--hid-only] [--isolate-keyboard]
              run [配置.json] [--stick-only] [--dry-run] [--trace]   启动映射，默认仅摇杆转方向键
              keys                              列出键盘输入及输出名称
              validate 配置.json                 校验配置
              save-default 目标.json [--wasd]   保存默认模板，防止覆盖已有文件
              save 来源.json 目标.json [--replace]  校验后保存
              export-karabiner 来源.json 目标.json     导出 V2 Pro 键盘规则
              permissions [--request]           检查输入监控和辅助功能权限
            """)
        case "scan" where args.count == 1:
            print(TartarusHID.inventory())
        case "keys" where args.count == 1:
            for key in Key.allCases {
                print("key:\(key.rawValue)   HID 0x\(String(key.hidUsage, radix: 16))")
            }
        case "permissions" where args.count == 1 || args == ["permissions", "--request"]:
            if args.count == 2 {
                _ = CGRequestListenEventAccess()
                _ = CGRequestPostEventAccess()
            }
            print("输入监控  \(TartarusHID.accessStatus())")
            print("辅助功能  \(CGPreflightPostEventAccess() ? "granted" : "denied")")
        case "validate" where args.count == 2:
            let settings = try Settings.load(args[1])
            print("配置有效  \(settings.profile.name)")
        case "save-default" where args.count == 2 || (args.count == 3 && args[2] == "--wasd"):
            try Settings(output: args.count == 3 ? .wasd : .arrows).save(args[1], replace: false)
            print("已保存 \(args[1])")
        case "save" where args.count == 3 || (args.count == 4 && args[3] == "--replace"):
            try Settings.load(args[1]).save(args[2], replace: args.count == 4)
            print("已保存 \(args[2])")
        case "export-karabiner" where args.count == 3:
            let settings = try Settings.load(args[1])
            let url = URL(fileURLWithPath: NSString(string: args[2]).expandingTildeInPath)
            try KarabinerExport.data(for: settings.profile).write(to: url, options: .withoutOverwriting)
            print("已导出 \(args[2])")
        case "capture":
            var options = Array(args.dropFirst())
            let raw = extract("--raw", from: &options)
            let hidOnly = extract("--hid-only", from: &options)
            let isolate = extract("--isolate-keyboard", from: &options)
            var seconds: Double?
            if options.count == 2, options[0] == "--seconds",
               let length = Double(options[1]), length.isFinite, 1...3600 ~= length {
                seconds = length
                options = []
            }
            guard options.isEmpty else { throw ToolError("capture [--raw] [--seconds N] [--hid-only] [--isolate-keyboard]") }
            try capture(raw: raw, seconds: seconds, hidOnly: hidOnly, isolate: isolate)
        case "run":
            var options = Array(args.dropFirst())
            let stickOnly = extract("--stick-only", from: &options)
            let dryRun = extract("--dry-run", from: &options)
            let trace = extract("--trace", from: &options)
            guard options.count <= 1, !options.contains(where: { $0.hasPrefix("--") }) else {
                throw ToolError("run [配置.json] [--stick-only] [--dry-run] [--trace]")
            }
            var settings = try options.first.map(Settings.load) ?? Settings()
            if stickOnly { settings.keyboardRemap = false }
            try run(settings, dryRun: dryRun, trace: trace)
        default:
            throw ToolError("参数无效。使用 tartarus help 查看命令。")
        }
    }

    static func capture(raw: Bool, seconds: Double?, hidOnly: Bool, isolate: Bool) throws {
        let usb = USBSession { event in
            switch event {
            case .connected: log("USB IF0 已打开。")
            case .status(let result): log("USB IF0 \(USBSession.describe(result))")
            case .disconnected(let result): log("USB IF0 已断开 \(USBSession.describe(result))")
            case .packet(let packet):
                if let frame = StickFrame(bytes: packet) {
                    let details = "XUSB LX=\(frame.leftX) LY=\(frame.leftY) RX=\(frame.rightX) RY=\(frame.rightY) buttons=0x\(String(frame.buttons, radix: 16))"
                    log(raw ? details + "  " + hex(packet) : details)
                } else {
                    log("XUSB 未识别报文  " + hex(packet))
                }
            }
        }
        let displayHID: (HIDEvent) -> Void = { event in
            if case .value(let input) = event, input.usagePage == 7,
               let usage = UInt16(exactly: input.usage), let key = Key.fromHIDUsage(usage) {
                log("\(event) key:\(key.rawValue)")
            } else {
                log(event.description)
            }
        }
        let keyboard = isolate ? HIDSession(mode: .seize([keyboardSource]), onEvent: displayHID) : nil
        let hid = HIDSession(mode: .monitor(rawReports: raw, excluding: isolate ? [keyboardSource] : []),
                             onEvent: displayHID)
        print("输入监控  \(TartarusHID.accessStatus())。只记录 RZ07-0552，按 Ctrl-C 结束。")
        try keyboard?.start()
        defer { keyboard?.stop() }
        try hid.start()
        defer { hid.stop() }
        if !hidOnly { usb.start() }
        defer { usb.stop() }
        wait(seconds: seconds)
    }

    static func run(_ settings: Settings, dryRun: Bool, trace: Bool) throws {
        if !dryRun && !CGPreflightPostEventAccess() {
            throw ToolError("请在「系统设置 → 隐私与安全性 → 辅助功能」允许启动本工具的应用。可用 permissions --request 请求权限。")
        }
        if settings.keyboardRemap && TartarusHID.accessStatus() != "granted" {
            throw ToolError("键盘改键需要「输入监控」权限。可用 permissions --request 请求权限。")
        }
        var mapper = try Mapper(profile: settings.profile)
        var bridge = StickBridge(source: settings.stickSource, orientation: settings.stickOrientation)
        var keyboardPressed = Set<Key>()
        let keyboard = KeyboardOutput()
        func apply(_ events: [KeyEvent]) {
            for event in events {
                if !dryRun { keyboard.send(event) }
                if dryRun || trace { log("\(event.pressed ? "DOWN" : "UP  ") \(event.key.rawValue)") }
            }
        }
        let hid = settings.keyboardRemap ? HIDSession(
            mode: dryRun ? .monitor(rawReports: false) : .seize([keyboardSource])
        ) { event in
            switch event {
            case .value(let input):
                guard input.device.source == keyboardSource && input.usagePage == 7,
                      let usage = UInt16(exactly: input.usage) else { return }
                guard let key = Key.fromHIDUsage(usage) else {
                    if trace && usage >= 4 { log("键盘键码 0x\(String(usage, radix: 16)) 尚无映射。") }
                    return
                }
                let pressed = input.value != 0
                if pressed { keyboardPressed.insert(key) } else { keyboardPressed.remove(key) }
                apply(mapper.button("key:" + key.rawValue, pressed: pressed, fallback: key))
            case .connected(let info) where info.source == keyboardSource:
                log("USB IF2 已打开。")
            case .disconnected(let info) where info.source == keyboardSource:
                for key in keyboardPressed.sorted(by: { $0.hidUsage < $1.hidUsage }) {
                    apply(mapper.button("key:" + key.rawValue, pressed: false))
                }
                keyboardPressed.removeAll()
                // Physical detach also clears toggled layers and any pending joystick state.
                apply(mapper.releaseAll())
                bridge.reset()
                log("USB IF2 已断开，已清空按键与层状态。")
            case .openFailed(let info, _) where info.source == keyboardSource:
                log(event.description)
                log("若 Karabiner 正在使用 V2 Pro，请关闭这台设备的 Modify events。")
            default: break
            }
        } : nil
        let usb = settings.profile.joystick != nil ? USBSession { event in
            switch event {
            case .connected:
                bridge.reset()
                log("USB IF0 已打开，请让摇杆回中。")
            case .status(let result):
                log("USB IF0 \(USBSession.describe(result))")
            case .disconnected(let result):
                apply(mapper.joystick(x: 0, y: 0))
                bridge.reset()
                log("USB IF0 已断开，已松开摇杆输出。\(USBSession.describe(result))")
            case .packet(let packet):
                let wasReady = bridge.ready
                if let position = bridge.accept(packet) {
                    if !wasReady { log("摇杆已回中，方向输出就绪。") }
                    apply(mapper.joystick(x: position.x, y: position.y))
                }
            }
        } : nil
        guard hid != nil || usb != nil else { throw ToolError("配置中没有启用键盘或摇杆。") }

        do {
            try hid?.start()
        } catch {
            throw ToolError("\(error.localizedDescription)\n可用 --stick-only 启动摇杆，再用 export-karabiner 将键盘配置交给 Karabiner。")
        }
        defer { hid?.stop() }
        usb?.start()
        defer { usb?.stop() }
        defer { apply(mapper.releaseAll()) }

        log("运行 \(settings.profile.name)\(dryRun ? "，仅追踪" : "")。按 Ctrl-C 结束。")
        wait()
    }

    static func wait(seconds: Double? = nil) {
        let signals = [SIGINT, SIGTERM, SIGHUP].map { number in
            signal(number, SIG_IGN)
            let source = DispatchSource.makeSignalSource(signal: number, queue: .main)
            source.setEventHandler { CFRunLoopStop(CFRunLoopGetMain()) }
            source.resume()
            return source
        }
        let timer = seconds.map { duration in
            Timer.scheduledTimer(withTimeInterval: duration, repeats: false) { _ in
                CFRunLoopStop(CFRunLoopGetMain())
            }
        }
        withExtendedLifetime(signals) { CFRunLoopRun() }
        timer?.invalidate()
    }

    static func log(_ text: String) {
        print(String(format: "%.3f", Date().timeIntervalSince1970) + "  " + text)
    }

    static func extract(_ flag: String, from options: inout [String]) -> Bool {
        guard let index = options.firstIndex(of: flag) else { return false }
        options.remove(at: index)
        return true
    }

    static func hex(_ packet: [UInt8]) -> String {
        packet.map { String(format: "%02x", $0) }.joined(separator: " ")
    }
}
