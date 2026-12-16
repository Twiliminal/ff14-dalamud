import AppKit
import XCTest
@testable import TartarusApp

final class LEDControlsTests: XCTestCase {
    @MainActor
    func testLightingPaneHasOneApplyActionAndExplicitOffDraft() async throws {
        _ = NSApplication.shared
        let controls = LEDControls()
        let content = controls.contentView
        content.setFrameSize(NSSize(width: 490, height: 320))
        content.layoutSubtreeIfNeeded()

        let apply = try XCTUnwrap(button(named: "应用本页", in: content))
        let off = try XCTUnwrap(button(named: "设为关闭", in: content))
        let effects = try XCTUnwrap(button(named: "静态颜色", in: content) as? NSPopUpButton)
        XCTAssertEqual(effects.itemTitles, [
            "静态颜色", "单色呼吸", "光谱循环", "波浪 · 从左到右", "波浪 · 从右到左"
        ])
        XCTAssertFalse(effects.isEnabled)
        XCTAssertFalse(apply.isEnabled)
        XCTAssertFalse(off.isEnabled)
        XCTAssertGreaterThan(apply.frame.width, 0)
        XCTAssertTrue(apply.target === controls)
        XCTAssertTrue(off.target === controls)
    }

    @MainActor
    func testApplyStagesFieldsTogetherAndRestoresOnlyTheSameSerial() async throws {
        _ = NSApplication.shared
        let fixture = try Fixture()
        defer { fixture.clear() }
        let controls = fixture.controls()
        let view = controls.contentView
        controls.refreshStatus()
        let slider = try XCTUnwrap(control(NSSlider.self, in: view))
        slider.doubleValue = 92
        XCTAssertTrue(slider.sendAction(slider.action, to: slider.target))
        let effect = try XCTUnwrap(control(NSPopUpButton.self, in: view))
        effect.selectItem(withTitle: "光谱循环")
        XCTAssertTrue(effect.sendAction(effect.action, to: effect.target))
        XCTAssertTrue(controls.isDirty)
        XCTAssertTrue(fixture.writes.isEmpty)

        try await controls.applyDraft()
        XCTAssertFalse(controls.isDirty)
        XCTAssertEqual(fixture.writes, [Fixture.Write(id: 100, brightness: 92, effect: .spectrum)])

        let restarted = fixture.controls()
        fixture.id = 200
        try await restarted.restoreSavedLighting()
        XCTAssertEqual(fixture.writes.last, Fixture.Write(id: 200, brightness: 92, effect: .spectrum))

        fixture.id = 300
        fixture.serial = "other-device"
        try await restarted.restoreSavedLighting()
        XCTAssertEqual(fixture.writes.count, 2)
        XCTAssertTrue(fixture.onboardWrites.isEmpty)
    }

    @MainActor
    func testOnboardWriteRequiresConfirmationAndIsNeverPartOfRestore() async throws {
        _ = NSApplication.shared
        let fixture = try Fixture()
        defer { fixture.clear() }
        let controls = fixture.controls()
        let view = controls.contentView
        controls.refreshStatus()
        let onboard = try XCTUnwrap(button(named: "写入首个板载灯光槽（实验，仅静态颜色）", in: view))
        XCTAssertTrue(onboard.isEnabled)
        onboard.state = .on
        XCTAssertTrue(onboard.sendAction(onboard.action, to: onboard.target))
        XCTAssertTrue(controls.draftRequiresOnboardConfirmation)

        do {
            try await controls.applyDraft()
            XCTFail("A persistent write must be confirmed")
        } catch {
            XCTAssertTrue(controls.isDirty)
            XCTAssertTrue(fixture.writes.isEmpty)
            XCTAssertTrue(fixture.onboardWrites.isEmpty)
        }

        try await controls.applyDraft(allowOnboardWrite: true)
        XCTAssertFalse(controls.isDirty)
        XCTAssertEqual(fixture.writes.count, 1)
        XCTAssertEqual(fixture.onboardWrites.count, 1)
        XCTAssertEqual(fixture.onboardWrites.first?.effect, fixture.writes.first?.effect)

        fixture.id = 200
        try await fixture.controls().restoreSavedLighting()
        XCTAssertEqual(fixture.writes.count, 2)
        XCTAssertEqual(fixture.onboardWrites.count, 1)
    }

    func testV2ProVolatileHardwareEffectPayloads() {
        typealias Request = LEDDevice.EffectRequest
        XCTAssertEqual(LEDDevice.effectRequests(for: .staticColor(red: 18, green: 52, blue: 86)), [
            Request(transaction: 0x1f, arguments: [0, 5, 1, 0, 0, 1, 18, 52, 86])
        ])
        XCTAssertEqual(LEDDevice.effectRequests(for: .breathingColor(red: 18, green: 52, blue: 86)), [
            Request(transaction: 0x3f, arguments: [0, 5, 2, 1, 0, 1, 18, 52, 86]),
            Request(transaction: 0x1f, arguments: [0, 5, 2, 1, 0, 1, 18, 52, 86])
        ])
        XCTAssertEqual(LEDDevice.effectRequests(for: .spectrum), [
            Request(transaction: 0x1f, arguments: [0, 5, 3, 0, 0, 0])
        ])
        XCTAssertEqual(LEDDevice.effectRequests(for: .wave(.leftToRight)), [
            Request(transaction: 0x1f, arguments: [0, 5, 4, 1, 0x28, 0])
        ])
        XCTAssertEqual(LEDDevice.effectRequests(for: .wave(.rightToLeft)), [
            Request(transaction: 0x1f, arguments: [0, 5, 4, 2, 0x28, 0])
        ])
        XCTAssertTrue(LEDDevice.effectRequests(for: .off).isEmpty)
    }

    func testFirstSlotUsesOnlyStaticColorAndDifferentStorageByte() {
        XCTAssertEqual(LEDDevice.firstSlotColorRequest(for: .staticColor(red: 18, green: 52, blue: 86)),
                       LEDDevice.EffectRequest(transaction: 0x1f, arguments: [1, 5, 1, 0, 0, 1, 18, 52, 86]))
        XCTAssertNil(LEDDevice.firstSlotColorRequest(for: .breathingColor(red: 18, green: 52, blue: 86)))
        XCTAssertNil(LEDDevice.firstSlotColorRequest(for: .spectrum))
        XCTAssertNil(LEDDevice.firstSlotColorRequest(for: .wave(.leftToRight)))
        XCTAssertNil(LEDDevice.firstSlotColorRequest(for: .off))
    }

    @MainActor
    private func button(named title: String, in view: NSView) -> NSButton? {
        if let button = view as? NSButton, button.title == title { return button }
        return view.subviews.lazy.compactMap { self.button(named: title, in: $0) }.first
    }

    @MainActor
    private func control<T: NSControl>(_ type: T.Type, in view: NSView) -> T? {
        if let match = view as? T { return match }
        return view.subviews.lazy.compactMap { self.control(type, in: $0) }.first
    }

    @MainActor
    private final class Fixture {
        struct Write: Equatable {
            let id: UInt64
            let brightness: UInt8?
            let effect: LEDDevice.Effect?
        }

        private let suite = "local.tartarus.lighting-test.\(UUID().uuidString)"
        private let defaults: UserDefaults
        var id: UInt64 = 100
        var serial = "original-device"
        var writes: [Write] = []
        var onboardWrites: [Write] = []

        init() throws {
            defaults = try XCTUnwrap(UserDefaults(suiteName: suite))
        }

        func clear() { defaults.removePersistentDomain(forName: suite) }

        func controls() -> LEDControls {
            let hardware = LEDControls.Hardware(read: { _ in 255 }, write: { id, brightness, effect in
                self.writes.append(Write(id: id, brightness: brightness, effect: effect))
                return brightness ?? 255
            }, writeFirstSlotColor: { id, effect in
                self.onboardWrites.append(Write(id: id, brightness: nil, effect: effect))
            })
            return LEDControls(hardware: hardware,
                               currentPresence: { .attached(.init(registryID: self.id)) },
                               serialLookup: { _ in self.serial }, preferences: defaults)
        }
    }
}
