import CoreGraphics
import Foundation
import IOKit
import OSLog
import TartarusCore
import TartarusRuntime

final class StickService {
    enum State: Equatable {
        case stopped
        case needsPermission
        case waitingForDevice
        case waitingForCenter
        case ready
        case failed(String)
    }

    private let logger = Logger(subsystem: "local.tartarus.v2pro.arrows", category: "Stick")
    private let keyboard = KeyboardOutput()
    private var mapper: Mapper?
    private var bridge = StickBridge()
    private var usb: USBSession?
    private var permissionTimer: Timer?
    private var shouldRun = false

    var onChange: (() -> Void)?
    private(set) var state = State.stopped {
        didSet {
            guard state != oldValue else { return }
            logger.notice("Stick status: \(String(describing: self.state), privacy: .public)")
            onChange?()
        }
    }

    func start() {
        guard !shouldRun else {
            refreshPermission(request: false)
            return
        }
        shouldRun = true
        let timer = Timer(timeInterval: 2, repeats: true) { [weak self] _ in
            self?.refreshPermission(request: false)
        }
        permissionTimer = timer
        RunLoop.main.add(timer, forMode: .common)
        refreshPermission(request: false)
    }

    func stop() {
        shouldRun = false
        permissionTimer?.invalidate()
        permissionTimer = nil
        closeInput()
        state = .stopped
    }

    func refreshPermission(request: Bool) {
        if request && !CGPreflightPostEventAccess() {
            _ = CGRequestPostEventAccess()
        }
        guard shouldRun else { return }
        guard CGPreflightPostEventAccess() else {
            closeInput()
            state = .needsPermission
            return
        }
        guard usb == nil else { return }

        let profile = Profile(
            name: "摇杆方向键",
            layers: ["base": [:]],
            joystick: JoystickConfig(deadZone: 0.35, hysteresis: 0.09, output: .arrows)
        )
        do {
            mapper = try Mapper(profile: profile)
        } catch {
            state = .failed(error.localizedDescription)
            return
        }

        let session = USBSession { [weak self] event in
            self?.receive(event)
        }
        usb = session
        state = .waitingForDevice
        session.start()
    }

    private func closeInput() {
        if let releases = mapper?.releaseAll() {
            send(releases)
        }
        mapper = nil
        bridge.reset()
        usb?.stop()
        usb = nil
    }

    private func receive(_ event: USBSession.Event) {
        switch event {
        case .connected:
            bridge.reset()
            state = .waitingForCenter
        case .disconnected:
            if let releases = mapper?.releaseAll() {
                send(releases)
            }
            bridge.reset()
            state = .waitingForDevice
        case .status(let result):
            if result == kIOReturnNoDevice {
                state = .waitingForDevice
            } else {
                state = .failed(USBSession.describe(result))
            }
        case .packet(let data):
            guard let position = bridge.accept(data) else { return }
            state = .ready
            if let events = mapper?.joystick(x: position.x, y: position.y) {
                send(events)
            }
        }
    }

    private func send(_ events: [KeyEvent]) {
        for event in events {
            keyboard.send(event)
        }
    }
}
