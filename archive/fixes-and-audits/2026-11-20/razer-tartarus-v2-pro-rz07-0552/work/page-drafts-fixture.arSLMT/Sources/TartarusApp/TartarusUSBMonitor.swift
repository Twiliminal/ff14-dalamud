import Foundation
import IOKit

final class TartarusUSBMonitor {
    struct Attachment: Equatable, Sendable {
        let registryID: UInt64
    }

    enum Presence: Equatable, Sendable {
        case absent
        case attached(Attachment)
        case multiple
        case unknown
    }

    private var port: IONotificationPortRef?
    private var iterators: [io_iterator_t] = []
    private(set) var presence: Presence = .unknown
    var onChange: ((Presence, Presence) -> Void)?

    // The notification port and callback both belong to the main queue.
    func start() {
        stop()
        presence = Self.current()
        guard let port = IONotificationPortCreate(kIOMainPortDefault) else { return }
        self.port = port
        IONotificationPortSetDispatchQueue(port, .main)

        for notification in [kIOFirstMatchNotification, kIOTerminatedNotification] {
            var iterator: io_iterator_t = 0
            let result = IOServiceAddMatchingNotification(
                port, notification, Self.matching(),
                { context, iterator in
                    TartarusUSBMonitor.drain(iterator)
                    guard let context else { return }
                    Unmanaged<TartarusUSBMonitor>.fromOpaque(context).takeUnretainedValue().refresh()
                },
                Unmanaged.passUnretained(self).toOpaque(),
                &iterator
            )
            if result == KERN_SUCCESS {
                iterators.append(iterator)
                Self.drain(iterator)
            }
        }

        refresh()
    }

    func stop() {
        if let port {
            IONotificationPortSetDispatchQueue(port, nil)
            IONotificationPortDestroy(port)
            self.port = nil
        }
        for iterator in iterators {
            IOObjectRelease(iterator)
        }
        iterators.removeAll()
    }

    deinit {
        stop()
    }

    func refresh() {
        let next = Self.current()
        guard next != presence else { return }
        let previous = presence
        presence = next
        onChange?(previous, next)
    }

    static func current() -> Presence {
        var iterator: io_iterator_t = 0
        guard IOServiceGetMatchingServices(kIOMainPortDefault, matching(), &iterator) == KERN_SUCCESS else {
            return .unknown
        }
        defer { IOObjectRelease(iterator) }
        let first = IOIteratorNext(iterator)
        guard first != 0 else { return .absent }
        defer { IOObjectRelease(first) }
        let other = IOIteratorNext(iterator)
        if other != 0 {
            IOObjectRelease(other)
            return .multiple
        }
        var id: UInt64 = 0
        guard IORegistryEntryGetRegistryEntryID(first, &id) == KERN_SUCCESS, id != 0 else {
            return .unknown
        }
        return .attached(Attachment(registryID: id))
    }

    private static func matching() -> CFDictionary {
        [
            kIOProviderClassKey: "IOUSBHostDevice",
            kIOPropertyMatchKey: ["idVendor": 0x1532, "idProduct": 0x02eb]
        ] as CFDictionary
    }

    private static func drain(_ iterator: io_iterator_t) {
        while case let service = IOIteratorNext(iterator), service != 0 {
            IOObjectRelease(service)
        }
    }
}
