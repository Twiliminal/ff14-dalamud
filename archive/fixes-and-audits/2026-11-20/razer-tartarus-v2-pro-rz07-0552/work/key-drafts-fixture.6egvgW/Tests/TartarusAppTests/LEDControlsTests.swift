import AppKit
import XCTest
@testable import TartarusApp

final class LEDControlsTests: XCTestCase {
    func testLightingPaneCanLayOutItsApplyButtons() async throws {
        try await MainActor.run {
            _ = NSApplication.shared
            let controls = LEDControls()
            let content = controls.contentView
            content.setFrameSize(NSSize(width: 490, height: 320))
            content.layoutSubtreeIfNeeded()

            let brightness = try XCTUnwrap(button(named: "应用亮度", in: content))
            let color = try XCTUnwrap(button(named: "应用颜色", in: content))
            let effects = try XCTUnwrap(button(named: "静态颜色", in: content) as? NSPopUpButton)
            XCTAssertEqual(effects.itemTitles, [
                "静态颜色", "单色呼吸", "光谱循环", "波浪 · 从左到右", "波浪 · 从右到左"
            ])
            XCTAssertFalse(effects.isEnabled)
            XCTAssertFalse(color.isEnabled)
            XCTAssertGreaterThan(brightness.frame.width, 0)
            XCTAssertEqual(brightness.frame.width, color.frame.width, accuracy: 1)
            XCTAssertTrue(brightness.target === controls)
            XCTAssertTrue(color.target === controls)
        }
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

    @MainActor
    private func button(named title: String, in view: NSView) -> NSButton? {
        if let button = view as? NSButton, button.title == title { return button }
        return view.subviews.lazy.compactMap { self.button(named: title, in: $0) }.first
    }
}
