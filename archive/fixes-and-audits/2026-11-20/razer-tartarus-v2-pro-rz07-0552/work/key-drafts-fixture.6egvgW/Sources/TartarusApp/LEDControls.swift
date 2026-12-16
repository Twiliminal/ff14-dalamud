import AppKit
import IOKit

@MainActor
final class LEDControls: NSObject {
    private enum Presence: Equatable {
        case absent
        case present(UInt64)
        case ambiguous
        case unknown
    }

    private enum EffectOption: Int, CaseIterable {
        case staticColor, breathing, spectrum, waveRight, waveLeft

        var title: String {
            switch self {
            case .staticColor: "静态颜色"
            case .breathing: "单色呼吸"
            case .spectrum: "光谱循环"
            case .waveRight: "波浪 · 从左到右"
            case .waveLeft: "波浪 · 从右到左"
            }
        }

        var needsColor: Bool { self == .staticColor || self == .breathing }

        func deviceEffect(red: UInt8, green: UInt8, blue: UInt8) -> LEDDevice.Effect {
            switch self {
            case .staticColor: .staticColor(red: red, green: green, blue: blue)
            case .breathing: .breathingColor(red: red, green: green, blue: blue)
            case .spectrum: .spectrum
            case .waveRight: .wave(.leftToRight)
            case .waveLeft: .wave(.rightToLeft)
            }
        }
    }

    private let device = LEDDevice()
    private let measuredBrightnessLabel = NSTextField(labelWithString: "设备灯光 · 等待读取")
    private let status = NSTextField(wrappingLabelWithString: "")
    private let readButton = NSButton()
    private let brightness = NSSlider()
    private let brightnessValue = NSTextField(labelWithString: "—")
    private let brightnessButton = NSButton()
    private let effectPicker = NSPopUpButton()
    private let color = NSColorWell()
    private let colorButton = NSButton()
    private let offButton = NSButton()

    private(set) lazy var contentView = makeContentView()
    private var presence: Presence?
    private var verifiedDevice: UInt64?
    private var measuredBrightness: UInt8?
    private var automaticReadsRemaining = 0
    private var operation: Task<Void, Never>?
    private var operationID: UUID?

    private(set) var brightnessSummary = "设备灯光 · 等待读取"

    func deactivateColorPanel() {
        color.deactivate()
    }

    func refreshStatus(reloadBrightness: Bool = false) {
        refreshPresence()
        if reloadBrightness { automaticReadsRemaining = 2 }
        guard operation == nil, automaticReadsRemaining > 0, case .present? = presence else { return }
        automaticReadsRemaining -= 1
        readLighting()
    }

    private func makeContentView() -> NSView {
        let content = NSView()
        measuredBrightnessLabel.font = .systemFont(ofSize: 13, weight: .medium)
        status.font = .systemFont(ofSize: 13)
        status.maximumNumberOfLines = 3

        configure(readButton, "刷新亮度", #selector(readLighting))
        configure(brightnessButton, "应用亮度", #selector(applyBrightness))
        configure(colorButton, "应用颜色", #selector(applyEffect))
        configure(offButton, "关闭灯光", #selector(turnOff))
        brightnessButton.widthAnchor.constraint(equalToConstant: 96).isActive = true

        brightness.minValue = 0
        brightness.maxValue = 255
        brightness.isContinuous = true
        brightness.target = self
        brightness.action = #selector(updateBrightnessValue)
        brightness.setAccessibilityLabel("灯光亮度")
        brightness.widthAnchor.constraint(equalToConstant: 136).isActive = true
        brightnessValue.font = .monospacedDigitSystemFont(ofSize: 12, weight: .medium)
        brightnessValue.alignment = .right
        brightnessValue.widthAnchor.constraint(equalToConstant: 45).isActive = true
        effectPicker.addItems(withTitles: EffectOption.allCases.map(\.title))
        effectPicker.target = self
        effectPicker.action = #selector(effectOptionChanged)
        effectPicker.setAccessibilityLabel("选择灯效")
        color.color = .systemBlue
        color.setAccessibilityLabel("灯效颜色")

        let intensityRow = makeRow("设置亮度", controls: [brightness, brightnessValue, brightnessButton])
        let effectSpacer = NSView()
        effectSpacer.setContentHuggingPriority(.defaultLow, for: .horizontal)
        let effectRow = makeRow("选择灯效", controls: [effectPicker, color, effectSpacer, colorButton])
        let divider = NSBox()
        divider.boxType = .separator

        let stack = NSStackView(views: [
            measuredBrightnessLabel, status, readButton, divider, intensityRow, effectRow, offButton
        ])
        stack.translatesAutoresizingMaskIntoConstraints = false
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 10
        stack.setCustomSpacing(14, after: readButton)
        stack.setCustomSpacing(14, after: divider)
        content.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.topAnchor.constraint(equalTo: content.topAnchor, constant: 24),
            stack.bottomAnchor.constraint(lessThanOrEqualTo: content.bottomAnchor, constant: -24),
            stack.leadingAnchor.constraint(equalTo: content.leadingAnchor, constant: 24),
            stack.trailingAnchor.constraint(equalTo: content.trailingAnchor, constant: -24),
            divider.widthAnchor.constraint(equalTo: stack.widthAnchor),
            status.widthAnchor.constraint(equalTo: stack.widthAnchor),
            colorButton.widthAnchor.constraint(equalTo: brightnessButton.widthAnchor),
            intensityRow.widthAnchor.constraint(equalTo: stack.widthAnchor),
            effectRow.widthAnchor.constraint(equalTo: stack.widthAnchor)
        ])

        effectOptionChanged()
        updateControls()
        return content
    }

    private func configure(_ button: NSButton, _ title: String, _ action: Selector) {
        button.title = title
        button.target = self
        button.action = action
        button.bezelStyle = .rounded
    }

    private func makeRow(_ heading: String, controls: [NSView]) -> NSStackView {
        let label = NSTextField(labelWithString: heading)
        label.widthAnchor.constraint(equalToConstant: 60).isActive = true
        let row = NSStackView(views: [label] + controls)
        row.alignment = .centerY
        row.spacing = 10
        return row
    }

    private func setStatus(_ message: String) {
        status.stringValue = message
        status.isHidden = message.isEmpty
    }

    private func refreshPresence() {
        let detected = Self.detectDevices()
        guard detected != presence else { return }
        presence = detected
        resetVerification()
        automaticReadsRemaining = 0

        switch detected {
        case .present:
            automaticReadsRemaining = 2
        case .ambiguous:
            setStatus("请只保留一台 V2 Pro 再操作。")
        case .absent, .unknown:
            setStatus("")
        }
        updateControls()
    }

    private func resetVerification() {
        verifiedDevice = nil
        measuredBrightness = nil
        operationID = nil
        operation?.cancel()
        operation = nil
    }

    private func updateControls() {
        let connected: Bool
        let canWrite: Bool
        if case .present(let registryID)? = presence {
            connected = true
            canWrite = verifiedDevice == registryID && operation == nil
        } else {
            connected = false
            canWrite = false
        }
        readButton.isEnabled = connected && operation == nil
        brightness.isEnabled = canWrite
        effectPicker.isEnabled = canWrite
        color.isEnabled = canWrite
        brightnessButton.isEnabled = canWrite
        colorButton.isEnabled = canWrite
        offButton.isEnabled = canWrite
        if verifiedDevice == nil { brightnessValue.stringValue = "—" }
        updateBrightnessSummary()
    }

    private func updateBrightnessSummary() {
        let summary: String
        switch presence {
        case .absent:
            summary = "设备灯光 · 等待 V2 Pro 接入"
        case .ambiguous:
            summary = "设备灯光 · 检测到多台 V2 Pro"
        case .unknown:
            summary = "设备灯光 · 无法识别"
        case .present:
            if let measuredBrightness {
                let percent = Int((Double(measuredBrightness) * 100 / 255).rounded())
                summary = "设备灯光 · 当前亮度 \(percent)%"
            } else {
                summary = operation != nil ? "设备灯光 · 正在读取" : "设备灯光 · 暂无亮度读数"
            }
        case nil:
            summary = "设备灯光 · 等待读取"
        }
        guard summary != brightnessSummary else { return }
        brightnessSummary = summary
        measuredBrightnessLabel.stringValue = summary
    }

    private static func detectDevices() -> Presence {
        let criteria: [String: Any] = [
            kIOProviderClassKey: "IOUSBHostDevice",
            kIOPropertyMatchKey: ["idVendor": 0x1532, "idProduct": 0x02eb]
        ]
        var iterator: io_iterator_t = 0
        guard IOServiceGetMatchingServices(kIOMainPortDefault, criteria as CFDictionary, &iterator) == KERN_SUCCESS
        else { return .unknown }
        defer { IOObjectRelease(iterator) }
        let connected = IOIteratorNext(iterator)
        guard connected != IO_OBJECT_NULL else { return .absent }
        defer { IOObjectRelease(connected) }
        let additional = IOIteratorNext(iterator)
        if additional != IO_OBJECT_NULL {
            IOObjectRelease(additional)
            return .ambiguous
        }
        var registryID: UInt64 = 0
        guard IORegistryEntryGetRegistryEntryID(connected, &registryID) == KERN_SUCCESS else { return .unknown }
        return .present(registryID)
    }

    @objc private func updateBrightnessValue() {
        brightnessValue.stringValue = "\(Int((brightness.doubleValue * 100 / 255).rounded()))%"
    }

    @objc private func readLighting() {
        runOperation(message: "正在读取亮度…", requiresVerification: false) { [device] in
            let value = try await device.readBrightness()
            return ("", value)
        }
    }

    @objc private func applyBrightness() {
        let rawValue = UInt8(brightness.doubleValue.rounded())
        let percent = brightnessValue.stringValue
        runOperation(message: "正在应用亮度…") { [device] in
            try await device.setBrightness(to: rawValue)
            return ("亮度已设置为 \(percent)。", rawValue)
        }
    }

    private var selectedEffect: EffectOption {
        EffectOption(rawValue: effectPicker.indexOfSelectedItem) ?? .staticColor
    }

    @objc private func effectOptionChanged() {
        let selected = selectedEffect
        if !selected.needsColor { color.deactivate() }
        color.isHidden = !selected.needsColor
        colorButton.title = selected == .staticColor ? "应用颜色" : "应用灯效"
    }

    @objc private func applyEffect() {
        let selected = selectedEffect
        let effect: LEDDevice.Effect
        if selected.needsColor {
            guard let rgb = color.color.usingColorSpace(.sRGB) else {
                setStatus("无法转换这个颜色，请重新选择。")
                return
            }
            func component(_ value: CGFloat) -> UInt8 {
                UInt8((min(max(value, 0), 1) * 255).rounded())
            }
            effect = selected.deviceEffect(red: component(rgb.redComponent), green: component(rgb.greenComponent),
                                           blue: component(rgb.blueComponent))
        } else {
            effect = selected.deviceEffect(red: 0, green: 0, blue: 0)
        }
        let title = selected.title
        runOperation(message: "正在应用「\(title)」…") { [device] in
            try await device.setEffect(effect)
            return ("设备已接收「\(title)」。", nil)
        }
    }

    @objc private func turnOff() {
        runOperation(message: "正在关闭灯光…") { [device] in
            try await device.setEffect(.off)
            return ("灯光已关闭。调高亮度即可重新点亮。", 0)
        }
    }

    private func runOperation(
        message: String,
        requiresVerification: Bool = true,
        _ change: @escaping () async throws -> (String, UInt8?)
    ) {
        refreshPresence()
        guard operation == nil, case .present(let registryID)? = presence,
              !requiresVerification || verifiedDevice == registryID else { return }

        let request = UUID()
        operationID = request
        setStatus(message)
        operation = Task { [weak self] in
            do {
                try Task.checkCancellation()
                let (message, value) = try await change()
                self?.finish(request, registryID: registryID, message: message, value: value, succeeded: true)
            } catch {
                self?.finish(request, registryID: registryID,
                             message: error.localizedDescription, value: nil, succeeded: false)
            }
        }
        updateControls()
    }

    private func finish(_ request: UUID, registryID: UInt64, message: String, value: UInt8?, succeeded: Bool) {
        guard operationID == request else { return }
        refreshPresence()
        guard operationID == request else { return }
        operation = nil
        operationID = nil
        verifiedDevice = succeeded ? registryID : nil
        setStatus(message)
        if let value {
            measuredBrightness = value
            brightness.doubleValue = Double(value)
            updateBrightnessValue()
        }
        if succeeded {
            automaticReadsRemaining = 0
        } else {
            measuredBrightness = nil
        }
        updateControls()
    }
}
