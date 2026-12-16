import Foundation
import XCTest
import TartarusCore

final class MapperTests: XCTestCase {
    func testButtonPressAndReleaseSuppressDuplicateInput() throws {
        var mapper = try Mapper(profile: Profile(name: "Test", layers: [
            "base": ["01": .key(.space), "02": .disabled]
        ]))

        XCTAssertEqual(mapper.button("01", pressed: true, fallback: .a), [down(.space)])
        XCTAssertEqual(mapper.button("01", pressed: true, fallback: .a), [])
        XCTAssertEqual(mapper.button("01", pressed: false), [up(.space)])
        XCTAssertEqual(mapper.button("01", pressed: false), [])
        XCTAssertEqual(mapper.button("02", pressed: true, fallback: .b), [])
        XCTAssertEqual(mapper.button("02", pressed: false), [])
        XCTAssertEqual(mapper.button("03", pressed: true, fallback: .c), [down(.c)])
        XCTAssertEqual(mapper.button("03", pressed: false), [up(.c)])
    }

    func testChordOrdersModifiersAndSharesOutputWithOtherInputs() throws {
        var mapper = try Mapper(profile: Profile(name: "Test", layers: [
            "base": ["01": .chord([.d, .leftShift, .leftCommand]), "02": .key(.leftShift)]
        ]))

        XCTAssertEqual(mapper.button("01", pressed: true), [down(.leftShift), down(.leftCommand), down(.d)])
        XCTAssertEqual(mapper.button("02", pressed: true), [])
        XCTAssertEqual(mapper.button("01", pressed: false), [up(.d), up(.leftCommand)])
        XCTAssertEqual(mapper.button("02", pressed: false), [up(.leftShift)])
    }

    func testLayerStackAndReleaseUsePressTimeBinding() throws {
        var mapper = try Mapper(profile: Profile(name: "Test", layers: [
            "base": ["01": .key(.a), "02": .key(.c), "hold": .momentaryLayer("move"), "toggle": .toggleLayer("alt")],
            "move": ["01": .key(.w), "02": .key(.x)],
            "alt": ["01": .key(.d)]
        ]))

        XCTAssertEqual(mapper.button("01", pressed: true), [down(.a)])
        XCTAssertEqual(mapper.button("hold", pressed: true), [])
        XCTAssertEqual(mapper.button("01", pressed: false), [up(.a)])
        XCTAssertEqual(mapper.button("01", pressed: true), [down(.w)])
        XCTAssertEqual(mapper.button("toggle", pressed: true), [])
        XCTAssertEqual(mapper.button("toggle", pressed: true), [])
        XCTAssertEqual(mapper.button("01", pressed: false), [up(.w)])
        XCTAssertEqual(mapper.button("01", pressed: true), [down(.d)])
        XCTAssertEqual(mapper.button("02", pressed: true), [down(.x)])
        XCTAssertEqual(mapper.button("hold", pressed: false), [])
        XCTAssertEqual(mapper.button("02", pressed: false), [up(.x)])
        XCTAssertEqual(mapper.button("01", pressed: false), [up(.d)])
        XCTAssertEqual(mapper.button("toggle", pressed: false), [])
        XCTAssertEqual(mapper.button("toggle", pressed: true), [])
        XCTAssertEqual(mapper.button("01", pressed: true), [down(.a)])
        XCTAssertEqual(mapper.releaseAll(), [up(.a)])
    }

    func testTwoButtonsCanHoldTheSameLayerIndependently() throws {
        var mapper = try Mapper(profile: Profile(name: "Test", layers: [
            "base": ["01": .key(.a), "L1": .momentaryLayer("move"), "L2": .momentaryLayer("move")],
            "move": ["01": .key(.w)]
        ]))

        XCTAssertEqual(mapper.button("L1", pressed: true), [])
        XCTAssertEqual(mapper.button("L2", pressed: true), [])
        XCTAssertEqual(mapper.button("L1", pressed: false), [])
        XCTAssertEqual(mapper.button("01", pressed: true), [down(.w)])
        XCTAssertEqual(mapper.button("L2", pressed: false), [])
        XCTAssertEqual(mapper.button("01", pressed: false), [up(.w)])
        XCTAssertEqual(mapper.button("01", pressed: true), [down(.a)])
    }

    func testJoystickHandlesNeutralDiagonalsAndDirectTransitions() throws {
        var mapper = try moveMapper(config: JoystickConfig(deadZone: 0.25, hysteresis: 0.05))

        XCTAssertEqual(mapper.joystick(x: 0.15, y: 0.15), [])
        XCTAssertEqual(mapper.joystick(x: 1, y: -1), [down(.w), down(.d)])
        XCTAssertEqual(mapper.joystick(x: 1, y: -1), [])
        XCTAssertEqual(mapper.joystick(x: 1, y: 0), [up(.w)])
        XCTAssertEqual(mapper.joystick(x: 0.22, y: 0), [])
        XCTAssertEqual(mapper.joystick(x: 0.19, y: 0), [up(.d)])
        XCTAssertEqual(mapper.joystick(x: 0.22, y: 0), [])
        XCTAssertEqual(mapper.joystick(x: -1, y: 1), [down(.s), down(.a)])
        XCTAssertEqual(mapper.joystick(x: 1, y: 1), [up(.a), down(.d)])
        XCTAssertEqual(mapper.joystick(x: -1, y: -1), [up(.d), up(.s), down(.w), down(.a)])
        XCTAssertEqual(mapper.joystick(x: 0, y: 0), [up(.a), up(.w)])
    }

    func testCardinalOnlyAndInvalidAxisValues() throws {
        var mapper = try moveMapper(config: JoystickConfig(diagonals: false))

        XCTAssertEqual(mapper.joystick(x: 0.5, y: -1), [down(.w)])
        XCTAssertEqual(mapper.joystick(x: 0, y: 1), [up(.w), down(.s)])
        XCTAssertEqual(mapper.joystick(x: .nan, y: 1), [up(.s)])
        XCTAssertEqual(mapper.joystick(x: -1, y: -0.2), [down(.a)])
        XCTAssertEqual(mapper.joystick(x: 0, y: .infinity), [up(.a)])
    }

    func testArrowOutputAndAngularHysteresisNearSectorEdge() throws {
        var mapper = try moveMapper(config: JoystickConfig(output: .arrows))

        XCTAssertEqual(mapper.joystick(x: 1, y: 0), [down(.rightArrow)])
        XCTAssertEqual(mapper.joystick(x: 1, y: 0.45), [])
        XCTAssertEqual(mapper.joystick(x: 1, y: 0.5), [down(.downArrow)])
        XCTAssertEqual(mapper.joystick(x: 1, y: 0.4), [])
        XCTAssertEqual(mapper.joystick(x: 1, y: 0.33), [up(.downArrow)])
        XCTAssertEqual(mapper.joystick(x: 0, y: 0), [up(.rightArrow)])
    }

    func testDisconnectClearsKeyboardAndJoystickState() throws {
        var mapper = try moveMapper(config: JoystickConfig())

        XCTAssertEqual(mapper.button("toggle", pressed: true), [])
        XCTAssertEqual(mapper.button("shift", pressed: true), [down(.leftShift)])
        XCTAssertEqual(mapper.joystick(x: 1, y: -1), [down(.w), down(.d)])
        XCTAssertEqual(mapper.button("up", pressed: true), [])
        XCTAssertEqual(mapper.joystick(x: 0, y: 0), [up(.d)])
        XCTAssertEqual(mapper.releaseAll(), [up(.w), up(.leftShift)])
        XCTAssertEqual(mapper.releaseAll(), [])
        XCTAssertEqual(mapper.button("up", pressed: false), [])
        XCTAssertEqual(mapper.button("01", pressed: true), [down(.a)])
        XCTAssertEqual(mapper.joystick(x: 0, y: -1), [down(.w)])
    }

    func testProfileRoundTripAndValidation() throws {
        let json = Data("""
        {
          "name": "Test",
          "baseLayer": "base",
          "layers": {
            "base": {
              "01": {"type":"key", "key":"w"},
              "02": {"type":"chord", "keys":["leftShift", "w"]},
              "03": {"type":"momentaryLayer", "layer":"alt"},
              "04": {"type":"toggleLayer", "layer":"alt"},
              "05": {"type":"disabled"}
            },
            "alt": {}
          },
          "joystick": {"deadZone":0.2}
        }
        """.utf8)
        let profile = try JSONDecoder().decode(Profile.self, from: json)
        XCTAssertEqual(profile.joystick, JoystickConfig(deadZone: 0.2))
        XCTAssertEqual(try JSONDecoder().decode(Profile.self, from: JSONEncoder().encode(profile)), profile)
        XCTAssertThrowsError(try Mapper(profile: Profile(name: "Test", layers: [:])))
        XCTAssertThrowsError(try Mapper(profile: Profile(name: "Test", layers: ["base": ["01": .chord([.w, .w])]])))
        XCTAssertThrowsError(try Mapper(profile: Profile(name: "Test", layers: ["base": ["01": .toggleLayer("missing")]])))
        XCTAssertThrowsError(try Mapper(profile: Profile(name: "Test", layers: ["base": [" 01": .key(.q)]])))
        XCTAssertThrowsError(try moveMapper(config: JoystickConfig(deadZone: 1)))
        XCTAssertThrowsError(try moveMapper(config: JoystickConfig(deadZone: 0.2, hysteresis: 0.3)))

        let missingLayer = Data("""
        {"name":"Test","baseLayer":"base","layers":{"base":{"01":{"type":"toggleLayer","layer":"elsewhere"}}}}
        """.utf8)
        XCTAssertThrowsError(try JSONDecoder().decode(Profile.self, from: missingLayer))
    }

    func testEveryKeyHasDistinctHIDAndVirtualCode() {
        XCTAssertEqual(Set(Key.allCases.map(\.virtualKeyCode)).count, Key.allCases.count)
        XCTAssertEqual(Set(Key.allCases.map(\.hidUsage)).count, Key.allCases.count)
        for key in Key.allCases {
            XCTAssertEqual(Key.fromHIDUsage(key.hidUsage), key)
        }
        XCTAssertNil(Key.fromHIDUsage(0))
    }

    private func moveMapper(config: JoystickConfig) throws -> Mapper {
        try Mapper(profile: Profile(name: "Test", layers: [
            "base": ["01": .key(.a), "up": .key(.w), "shift": .key(.leftShift), "toggle": .toggleLayer("alt")],
            "alt": ["01": .key(.b)]
        ], joystick: config))
    }

    private func down(_ key: Key) -> KeyEvent {
        KeyEvent(key: key, pressed: true)
    }

    private func up(_ key: Key) -> KeyEvent {
        KeyEvent(key: key, pressed: false)
    }
}
