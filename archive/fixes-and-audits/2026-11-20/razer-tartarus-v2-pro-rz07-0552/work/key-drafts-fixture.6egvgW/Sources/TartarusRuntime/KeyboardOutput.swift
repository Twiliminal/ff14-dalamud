import CoreGraphics
import Foundation
import TartarusCore

public final class KeyboardOutput {
    private var modifiers = Set<Key>()
    private let source = CGEventSource(stateID: .privateState)

    public init() {}

    static let eventTag: Int64 = 0x54415254

    public func send(_ event: KeyEvent) {
        guard let cgEvent = CGEvent(
            keyboardEventSource: source,
            virtualKey: event.key.virtualKeyCode,
            keyDown: event.pressed
        ) else { return }

        if event.key.modifier != nil {
            if event.pressed {
                modifiers.insert(event.key)
            } else {
                modifiers.remove(event.key)
            }
            cgEvent.type = .flagsChanged
        }
        var flags = CGEventFlags()
        for key in modifiers {
            switch key.modifier {
            case .command: flags.insert(.maskCommand)
            case .control: flags.insert(.maskControl)
            case .option: flags.insert(.maskAlternate)
            case .shift: flags.insert(.maskShift)
            case nil: break
            }
        }
        cgEvent.flags = flags
        cgEvent.setIntegerValueField(.keyboardEventAutorepeat, value: 0)
        cgEvent.setIntegerValueField(.eventSourceUserData, value: Self.eventTag)
        cgEvent.post(tap: .cghidEventTap)
    }
}
