import Foundation

public struct KeyEvent: Equatable, Sendable {
    public let key: Key
    public let pressed: Bool

    public init(key: Key, pressed: Bool) {
        self.key = key
        self.pressed = pressed
    }
}

public struct Mapper {
    private enum LayerOwner: Equatable {
        case button(String)
        case toggle(String)
    }

    private struct ActiveLayer {
        let name: String
        let owner: LayerOwner
    }

    public let profile: Profile
    private var activeLayers: [ActiveLayer] = []
    private var pressedBindings: [String: Binding] = [:]
    private var keyCounts: [Key: Int] = [:]
    private var keyOrder: [Key] = []
    private var joystickSector: Int?

    public init(profile: Profile) throws {
        try profile.validate()
        self.profile = profile
    }

    /// Captures the binding at press time so a layer change cannot alter its release.
    public mutating func button(_ source: String, pressed: Bool, fallback: Key? = nil) -> [KeyEvent] {
        if pressed {
            guard pressedBindings[source] == nil else { return [] }
            let binding = binding(for: source) ?? fallback.map(Binding.key) ?? .disabled
            pressedBindings[source] = binding

            switch binding {
            case .key(let key):
                return press([key])
            case .chord(let keys):
                let orderedKeys = keys.filter { $0.modifier != nil } + keys.filter { $0.modifier == nil }
                pressedBindings[source] = .chord(orderedKeys)
                return press(orderedKeys)
            case .momentaryLayer(let layer):
                activeLayers.append(ActiveLayer(name: layer, owner: .button(source)))
            case .toggleLayer(let layer):
                let owner = LayerOwner.toggle(layer)
                if let index = activeLayers.firstIndex(where: { $0.owner == owner }) {
                    activeLayers.remove(at: index)
                } else {
                    activeLayers.append(ActiveLayer(name: layer, owner: owner))
                }
            case .disabled:
                break
            }
        } else if let binding = pressedBindings.removeValue(forKey: source) {
            switch binding {
            case .key(let key):
                return release([key])
            case .chord(let keys):
                return release(keys.reversed())
            case .momentaryLayer:
                activeLayers.removeAll { $0.owner == .button(source) }
            case .toggleLayer, .disabled:
                break
            }
        }
        return []
    }

    /// Accepts normalized coordinates. Positive x is right and positive y is down.
    public mutating func joystick(x: Double, y: Double) -> [KeyEvent] {
        guard let config = profile.joystick else { return [] }
        let nextSector = Self.movementSector(x: x, y: y, config: config, previous: joystickSector)
        guard nextSector != joystickSector else { return [] }

        let oldKeys = Self.movementKeys(sector: joystickSector, config: config)
        let nextKeys = Self.movementKeys(sector: nextSector, config: config)
        let released = oldKeys.reversed().filter { !nextKeys.contains($0) }
        let pressed = nextKeys.filter { !oldKeys.contains($0) }
        joystickSector = nextSector
        let upEvents = release(released)
        return upEvents + press(pressed)
    }

    /// Clears held inputs, stick state, and all active layers on disconnect or profile replacement.
    public mutating func releaseAll() -> [KeyEvent] {
        let events = keyOrder.reversed().map { KeyEvent(key: $0, pressed: false) }
        keyOrder.removeAll()
        keyCounts.removeAll()
        pressedBindings.removeAll()
        joystickSector = nil
        activeLayers.removeAll()
        return events
    }

    private func binding(for source: String) -> Binding? {
        for layer in activeLayers.reversed() {
            if let binding = profile.layers[layer.name]?[source] {
                return binding
            }
        }
        return profile.layers[profile.baseLayer]?[source]
    }

    private mutating func press(_ keys: [Key]) -> [KeyEvent] {
        var events: [KeyEvent] = []
        for key in keys {
            let oldCount = keyCounts[key, default: 0]
            keyCounts[key] = oldCount + 1
            if oldCount == 0 {
                keyOrder.append(key)
                events.append(KeyEvent(key: key, pressed: true))
            }
        }
        return events
    }

    private mutating func release(_ keys: [Key]) -> [KeyEvent] {
        var events: [KeyEvent] = []
        for key in keys {
            guard let count = keyCounts[key] else { continue }
            if count == 1 {
                keyCounts.removeValue(forKey: key)
                keyOrder.removeAll { $0 == key }
                events.append(KeyEvent(key: key, pressed: false))
            } else {
                keyCounts[key] = count - 1
            }
        }
        return events
    }

    private static func movementSector(x: Double, y: Double, config: JoystickConfig, previous: Int?) -> Int? {
        guard x.isFinite, y.isFinite else { return nil }
        let horizontal = min(1, max(-1, x))
        let vertical = min(1, max(-1, y))
        let threshold = previous == nil ? config.deadZone : config.deadZone - config.hysteresis
        guard hypot(horizontal, vertical) > threshold else { return nil }

        let angle = atan2(vertical, horizontal)
        let sectorWidth = config.diagonals ? Double.pi / 4 : Double.pi / 2
        if let previous {
            let previousCenter = Double(previous) * sectorWidth
            let deviation = abs((angle - previousCenter).remainder(dividingBy: 2 * .pi))
            let angularHysteresis = Double.pi / 60
            if deviation < sectorWidth / 2 + angularHysteresis {
                return previous
            }
        }
        return Int((angle / sectorWidth).rounded())
    }

    private static func movementKeys(sector: Int?, config: JoystickConfig) -> [Key] {
        guard let sector else { return [] }
        let keys: (up: Key, left: Key, down: Key, right: Key)
        switch config.output {
        case .wasd: keys = (.w, .a, .s, .d)
        case .arrows: keys = (.upArrow, .leftArrow, .downArrow, .rightArrow)
        }
        switch config.diagonals ? sector : sector * 2 {
        case 0: return [keys.right]
        case 1: return [keys.down, keys.right]
        case 2: return [keys.down]
        case 3: return [keys.down, keys.left]
        case -3: return [keys.up, keys.left]
        case -2: return [keys.up]
        case -1: return [keys.up, keys.right]
        default: return [keys.left]
        }
    }
}
