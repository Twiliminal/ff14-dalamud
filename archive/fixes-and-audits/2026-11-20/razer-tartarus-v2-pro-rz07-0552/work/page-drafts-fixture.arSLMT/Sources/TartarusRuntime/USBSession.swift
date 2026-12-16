import Foundation
import HIDUSB

public final class USBSession {
    public enum Event {
        case connected
        case status(Int32)
        case disconnected(Int32)
        case packet([UInt8])
    }

    private var device: OpaquePointer?
    private var timer: Timer?
    private var failed = false
    private var lastStatus: Int32?
    private var lastPacket: [UInt8] = []
    private let onEvent: (Event) -> Void

    public init(onEvent: @escaping (Event) -> Void) {
        self.onEvent = onEvent
    }

    public func start() {
        guard timer == nil else { return }
        let retryTimer = Timer(timeInterval: 1, repeats: true) { [weak self] _ in
            self?.tick()
        }
        timer = retryTimer
        RunLoop.main.add(retryTimer, forMode: .common)
        tick()
    }

    public func stop() {
        timer?.invalidate()
        timer = nil
        if let device {
            tartarus_usb_close(device)
            self.device = nil
        }
        failed = false
        lastPacket = []
        lastStatus = nil
    }

    private func tick() {
        if let device, failed {
            tartarus_usb_close(device)
            self.device = nil
        }
        guard device == nil else { return }
        failed = false
        lastPacket = []

        var status: Int32 = 0
        device = tartarus_usb_open({ context, result, bytes, length in
            guard let context else { return }
            let session = Unmanaged<USBSession>.fromOpaque(context).takeUnretainedValue()
            session.receive(result: result, bytes: bytes, length: length)
        }, Unmanaged.passUnretained(self).toOpaque(), &status)
        if device != nil {
            lastStatus = nil
            onEvent(.connected)
        } else if lastStatus != status {
            lastStatus = status
            onEvent(.status(status))
        }
    }

    private func receive(result: Int32, bytes: UnsafePointer<UInt8>?, length: Int) {
        guard result == 0, let bytes else {
            failed = true
            onEvent(.disconnected(result))
            return
        }
        let packet = Array(UnsafeBufferPointer(start: bytes, count: length))
        guard packet != lastPacket else { return }
        lastPacket = packet
        onEvent(.packet(packet))
    }

    public static func describe(_ result: Int32) -> String {
        let code = String(format: "0x%08x", UInt32(bitPattern: result))
        return String(cString: tartarus_usb_error(result)) + " (" + code + ")"
    }
}
