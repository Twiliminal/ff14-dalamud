import Foundation
import XCTest
@testable import TartarusApp

final class PeripheralKarabinerTests: XCTestCase {
    private typealias Rules = PeripheralKarabiner
    private typealias Object = [String: Any]

    func testSavedLayersRetainNewestActivationChecksAndBaseFallback() throws {
        let bindings: [Rules.Binding] = [
            .init(input: .pointingButton(4), output: .key(.w)),
            .init(input: .pointingButton(4), output: .key(.a), layer: "编辑"),
            .init(input: .pointingButton(4), output: .key(.b), layer: "游戏"),
            .init(input: .key(.digit1), output: .holdLayer("编辑")),
            .init(input: .key(.digit2), output: .toggleLayer("游戏"))
        ]
        try withFixture { file in
            try Rules.apply(bindings, for: .nagaBluetooth, at: file)
            let loaded = try Rules.status(for: .nagaBluetooth, at: file)
            XCTAssertTrue(loaded.isEnabled)
            XCTAssertEqual(loaded.bindings, bindings)
            XCTAssertTrue(loaded.requiresDeviceEnable)

            let root = try object(at: file)
            let active = try XCTUnwrap((root["profiles"] as? [Object])?.first)
            let section = try XCTUnwrap(active["complex_modifications"] as? Object)
            let managed = try XCTUnwrap((section["rules"] as? [Object])?.first)
            let manipulators = try XCTUnwrap(managed["manipulators"] as? [Object])
            let hold = try XCTUnwrap(manipulators.first { (($0["from"] as? Object)?["key_code"] as? Int) == 30 })
            let toggle = try XCTUnwrap(manipulators.first { (($0["from"] as? Object)?["key_code"] as? Int) == 31 })
            let holdVariable = try XCTUnwrap((((hold["to"] as? [Object])?.first)?["set_variable"] as? Object)?["name"] as? String)
            let toggleVariable = try XCTUnwrap((((toggle["to"] as? [Object])?.first)?["set_variable"] as? Object)?["name"] as? String)
            let holdReset = try XCTUnwrap(((hold["to_after_key_up"] as? [Object])?.first)?["set_variable"] as? Object)
            XCTAssertEqual(holdReset["name"] as? String, holdVariable)
            XCTAssertEqual(holdReset["value"] as? Int, 0)

            let candidates = manipulators.filter { (($0["from"] as? Object)?["pointing_button"] as? Int) == 4 }
            XCTAssertEqual(candidates.count, 3)
            let conditions = try candidates.map { try XCTUnwrap($0["conditions"] as? [Object]) }
            let expressions = Set(conditions.compactMap { $0.last?["expression"] as? String })
            XCTAssertEqual(expressions, [
                "(\(holdVariable) > 0) and (\(holdVariable) > \(toggleVariable))",
                "(\(toggleVariable) > 0) and (\(toggleVariable) > \(holdVariable))"
            ])
            XCTAssertEqual(conditions.last?.count, 1)
            let fallback = try XCTUnwrap((candidates.last?["to"] as? [Object])?.first)
            XCTAssertEqual(fallback["key_code"] as? Int, 0x1a)
            for ruleConditions in conditions {
                let ids = try XCTUnwrap((ruleConditions.first?["identifiers"] as? [Object])?.first)
                XCTAssertEqual(ids["vendor_id"] as? Int, 0x068e)
                XCTAssertEqual(ids["product_id"] as? Int, 0x00b5)
            }
        }
    }

    func testSaveAndRemovePreserveOtherSettingsAndRejectStaleEdits() throws {
        try withFixture { file in
            let original = try object(at: file)
            let initial = try Rules.status(for: .nagaBluetooth, at: file)
            let naga: [Rules.Binding] = [.init(input: .key(.q), output: .key(.f1))]
            let tartarus: [Rules.Binding] = [.init(input: .key(.q), output: .key(.f2))]
            try Rules.apply(naga, for: .nagaBluetooth, expected: initial, at: file)
            let savedData = try Data(contentsOf: file)
            XCTAssertThrowsError(try Rules.apply(tartarus, for: .nagaBluetooth, expected: initial, at: file))
            XCTAssertThrowsError(try Rules.apply([.init(input: .pointingButton(1), output: .disabled)], for: .nagaBluetooth, at: file))
            XCTAssertEqual(try Data(contentsOf: file), savedData)

            try Rules.apply(tartarus, for: .tartarus, at: file)
            try Rules.remove(for: .nagaBluetooth, at: file)
            XCTAssertEqual(try Rules.status(for: .tartarus, at: file).bindings, tartarus)
            try Rules.remove(for: .tartarus, at: file)
            XCTAssertEqual(try object(at: file) as NSDictionary, original as NSDictionary)
        }
    }

    func testEditorAppliesOtherDeviceDraftsAndKeepsConflictingDraft() async throws {
        try await MainActor.run {
            try withFixture { file in
                let editor = PeripheralMappingsEditor(configurationURL: file, rulesAvailable: { true })
                let tartarus = Rules.Binding(input: .key(.q), output: .key(.f2))
                let bluetooth = Rules.Binding(input: .key(.q), output: .key(.f3))
                let receiver = Rules.Binding(input: .key(.q), output: .key(.f4))
                let external = Rules.Binding(input: .key(.q), output: .key(.f5))
                editor.refresh()
                editor.remember(tartarus, replacing: nil)
                editor.device = .nagaBluetooth
                editor.remember(bluetooth, replacing: nil)
                editor.device = .nagaReceiver
                editor.remember(receiver, replacing: nil)
                XCTAssertEqual(editor.dirtyDevices, [.tartarus, .nagaBluetooth, .nagaReceiver])

                try Rules.apply([external], for: .nagaReceiver, at: file)
                XCTAssertNil(try editor.applyDraft(for: .tartarus))
                XCTAssertNotNil(try editor.applyDraft(for: .nagaBluetooth))
                XCTAssertThrowsError(try editor.applyDraft(for: .nagaReceiver))
                XCTAssertEqual(editor.device, .nagaReceiver)
                XCTAssertEqual(editor.dirtyDevices, [.nagaReceiver])
                XCTAssertEqual(editor.bindings, [receiver])
                XCTAssertEqual(try Rules.status(for: .tartarus, at: file).bindings, [tartarus])
                XCTAssertEqual(try Rules.status(for: .nagaBluetooth, at: file).bindings, [bluetooth])
                XCTAssertEqual(try Rules.status(for: .nagaReceiver, at: file).bindings, [external])
            }
        }
    }

    func testUndoScopedEnableRestoresIgnoreAndPreservesManualEdits() throws {
        try withFixture { file in
            var root = try object(at: file)
            var profiles = try XCTUnwrap(root["profiles"] as? [Object])
            var devices = try XCTUnwrap(profiles[0]["devices"] as? [Object])
            let naga: Object = ["vendor_id": 0x068e, "product_id": 0x00b5,
                                "is_keyboard": true, "is_pointing_device": true]
            let otherNaga: Object = ["vendor_id": 0x1532, "product_id": 0x00b4, "is_pointing_device": true]
            devices.append([
                "identifiers": naga, "ignore": false, "mouse_flip_y": true,
                "tartarus_mac_enable": ["version": 1, "created": false, "original_ignore": true]
            ])
            devices.append([
                "identifiers": otherNaga, "ignore": false,
                "tartarus_mac_enable": ["version": 1, "created": true, "original_ignore": NSNull()]
            ])
            profiles[0]["devices"] = devices
            root["profiles"] = profiles
            try JSONSerialization.data(withJSONObject: root).write(to: file)

            let before = try Rules.status(for: .nagaBluetooth, at: file)
            XCTAssertFalse(before.requiresDeviceEnable)
            XCTAssertTrue(before.isDeviceEnableManaged)
            try Rules.revertDeviceEvents(for: .nagaBluetooth, expected: before, at: file)
            let after = try Rules.status(for: .nagaBluetooth, at: file)
            XCTAssertTrue(after.requiresDeviceEnable)
            XCTAssertFalse(after.isDeviceEnableManaged)
            let updated = try object(at: file)
            let active = try XCTUnwrap((updated["profiles"] as? [Object])?.first)
            let restored = try XCTUnwrap(active["devices"] as? [Object])
            XCTAssertEqual(restored[1]["ignore"] as? Bool, true)
            XCTAssertEqual(restored[1]["mouse_flip_y"] as? Bool, true)
            XCTAssertNil(restored[1]["tartarus_mac_enable"])
            XCTAssertEqual(restored[0] as NSDictionary, devices[0] as NSDictionary)
            XCTAssertEqual(restored[2] as NSDictionary, devices[2] as NSDictionary)
        }
    }

    private func withFixture(_ body: (URL) throws -> Void) throws {
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: false)
        defer { try? FileManager.default.removeItem(at: directory) }
        let file = directory.appendingPathComponent("karabiner.json")
        try Data("""
        {
          "profiles": [
            {
              "name": "Active profile", "selected": true,
              "devices": [{"identifiers": {"vendor_id": 222, "product_id": 10}, "ignore": false}],
              "complex_modifications": {
                "parameters": {"basic.to_if_alone_timeout_milliseconds": 1234},
                "rules": [{"description": "Other rule", "manipulators": [{"type": "basic", "from": {"key_code": "b"}, "to": [{"key_code": "v"}]}]}]
              }
            },
            {"name": "Other profile", "virtual_hid_keyboard": {"keyboard_type": "iso"}}
          ],
          "global": {"show_in_menu_bar": true}
        }
        """.utf8).write(to: file)
        try body(file)
    }

    private func object(at url: URL) throws -> Object {
        try XCTUnwrap(try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? Object)
    }
}
