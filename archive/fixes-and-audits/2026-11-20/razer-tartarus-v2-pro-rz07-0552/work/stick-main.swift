import Foundation
import CoreGraphics
import TartarusCore

@main
struct StickTest {
    static func main() throws {
        setlinebuf(stdout)
        guard CGPreflightPostEventAccess() else {
            print("Quartz output permission unavailable")
            return
        }
        let profile = Profile(
            name: "Game test", layers: ["base": [:]],
            joystick: JoystickConfig(deadZone: 0.35, hysteresis: 0.09)
        )
        var mapper = try Mapper(profile: profile)
        var bridge = StickBridge()
        let keyboard = KeyboardOutput()
        func apply(_ events: [KeyEvent]) {
            for event in events {
                keyboard.send(event)
                print(Date().timeIntervalSince1970, event.pressed ? "DOWN" : "UP", event.key.rawValue)
            }
        }
        let usb = USBSession { event in
            switch event {
            case .connected:
                bridge.reset()
                print("CONNECTED RZ07-0552, awaiting neutral")
            case .status(let result):
                print("UNAVAILABLE", USBSession.describe(result))
            case .disconnected(let result):
                bridge.reset()
                apply(mapper.releaseAll())
                print("DISCONNECTED", USBSession.describe(result))
            case .packet(let packet):
                let wasReady = bridge.ready
                if let position = bridge.accept(packet) {
                    if !wasReady { print("CENTERED; stick output enabled") }
                    apply(mapper.joystick(x: position.x, y: position.y))
                }
            }
        }
        let signals = [SIGINT, SIGTERM, SIGHUP].map { sig in
            signal(sig, SIG_IGN)
            let source = DispatchSource.makeSignalSource(signal: sig, queue: .main)
            source.setEventHandler { CFRunLoopStop(CFRunLoopGetMain()) }
            source.resume()
            return source
        }
        let timeout = Timer.scheduledTimer(withTimeInterval: 300, repeats: false) { _ in
            CFRunLoopStop(CFRunLoopGetMain())
        }
        withExtendedLifetime(signals) {
            usb.start()
            CFRunLoopRun()
            usb.stop()
            apply(mapper.releaseAll())
        }
        timeout.invalidate()
    }
}
