import AppKit
import AVFoundation
import WebKit

// Only the official raidboss page connected to the local OverlayPlugin may speak.
@MainActor
final class LocalVoice: NSObject, WKScriptMessageHandlerWithReply, AVSpeechSynthesizerDelegate {
    static let shared = LocalVoice()
    private static let key = "BunnyHUD.LocalVoice"
    private static let handler = "bunnyVoice"
    private let toggle = NSMenuItem(title: "ACT 本地语音", action: #selector(switchMode), keyEquivalent: "")
    private let test = NSMenuItem(title: "试听本地语音", action: #selector(preview), keyEquivalent: "")
    private let speaker = AVSpeechSynthesizer()
    private lazy var voice = AVSpeechSynthesisVoice(identifier: "com.apple.voice.compact.zh-CN.Tingting")
        ?? AVSpeechSynthesisVoice.speechVoices().first { $0.language == "zh-CN" }
    private var enabled = UserDefaults.standard.object(forKey: key) as? Bool ?? true
    private weak var page: WKWebView?
    private var active: AVSpeechUtterance?
    private var pending = [String]()
    private var deadline: DispatchWorkItem?
    private var watchdog: DispatchWorkItem?
    private var lastText = ""
    private var lastTime: TimeInterval = 0
    private var warming = false
    private var ready = false
    private var failed = false

    static func allowed(_ url: URL?) -> Bool {
        guard let url, url.scheme == "https", url.host == "overlayplugin.github.io",
              url.port == nil || url.port == 443, url.path == "/cactbot/ui/raidboss/raidboss.html",
              let query = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems,
              !query.contains(where: { $0.name == "remote" && $0.value != "0" }),
              let value = query.first(where: { $0.name == "OVERLAY_WS" })?.value,
              let ws = URL(string: value), ["ws", "wss"].contains(ws.scheme ?? "") else { return false }
        return ["localhost", "127.0.0.1", "[::1]"].contains(ws.host ?? "")
    }

    func installMenu() {
        speaker.delegate = self
        for item in [test, toggle] {
            item.target = self
            NSApp.windowsMenu?.insertItem(item, at: min(1, NSApp.windowsMenu?.numberOfItems ?? 0))
        }
        showState()
    }

    func attach(_ view: WKWebView, to url: URL) {
        let controller = view.configuration.userContentController
        controller.removeScriptMessageHandler(forName: Self.handler, contentWorld: .page)
        if page === view { page = nil; showState() }
        guard Self.allowed(url) else { return }
        controller.addScriptMessageHandler(self, contentWorld: .page, name: Self.handler)
    }

    private func showState() {
        toggle.state = enabled ? .on : .off
        let status: String
        if !enabled { status = "使用原 ACT" }
        else if failed { status = "已回退 ACT" }
        else if page == nil { status = "等待 cactbot" }
        else if warming { status = "预热中" }
        else { status = voice?.name == "Tingting" ? "婷婷" : (voice?.name ?? "无中文语音") }
        toggle.title = "ACT 本地语音（" + status + "）"
        test.isHidden = !enabled || failed || page == nil
    }

    @objc private func switchMode() {
        enabled.toggle()
        UserDefaults.standard.set(enabled, forKey: Self.key)
        clear()
        if enabled { prepare() }
        showState()
    }

    @objc private func preview() {
        guard enabled, !failed, ready, active == nil else { return }
        play("本地语音测试")
    }

    func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage,
                               replyHandler: @escaping (Any?, String?) -> Void) {
        guard message.frameInfo.isMainFrame, let view = message.webView,
              Self.allowed(view.url), message.frameInfo.securityOrigin.host == "overlayplugin.github.io",
              let body = message.body as? [String: String] else { replyHandler(false, nil); return }
        if body["action"] == "ready" {
            page = view
            prepare()
            showState()
            replyHandler(enabled && !failed, nil)
            return
        }
        guard body["action"] == "say", enabled, !failed, voice != nil,
              let text = body["text"]?.trimmingCharacters(in: .whitespacesAndNewlines),
              !text.isEmpty, text.utf16.count <= 256 else { replyHandler(false, nil); return }
        enqueue(text)
        replyHandler(true, nil)
    }

    private func prepare() {
        guard enabled, page != nil, !ready, active == nil else { return }
        failed = voice == nil
        if !failed { play("一", silent: true) }
    }

    private func clear() {
        deadline?.cancel()
        deadline = nil
        watchdog?.cancel()
        active = nil
        pending.removeAll()
        lastText = ""
        warming = false
        ready = false
        speaker.stopSpeaking(at: .immediate)
    }

    private func enqueue(_ text: String) {
        let now = ProcessInfo.processInfo.systemUptime
        if text == lastText && now - lastTime < 0.30 { return }
        lastText = text
        lastTime = now
        guard active != nil else { play(text); return }
        if !pending.contains(text) {
            if pending.count == 3 { pending.removeFirst() }
            pending.append(text)
        }
        // Don't let one long sentence delay later mechanics indefinitely.
        guard deadline == nil else { return }
        let work = DispatchWorkItem { [weak self] in
            guard let self, !self.pending.isEmpty else { return }
            self.active = nil
            self.speaker.stopSpeaking(at: .immediate)
            self.next()
        }
        deadline = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.75, execute: work)
    }

    private func next() {
        watchdog?.cancel()
        deadline?.cancel()
        deadline = nil
        active = nil
        if warming {
            warming = false
            ready = true
            showState()
        }
        if !pending.isEmpty {
            let group = pending.joined(separator: "，")
            pending.removeAll()
            play(group)
        }
    }

    private func play(_ text: String, silent: Bool = false) {
        let utterance = AVSpeechUtterance(string: text)
        utterance.voice = voice
        utterance.rate = 0.54
        utterance.volume = silent ? 0 : 1
        utterance.preUtteranceDelay = 0
        utterance.postUtteranceDelay = 0
        active = utterance
        warming = silent
        let timeout = DispatchWorkItem { [weak self, weak utterance] in
            guard let self, let utterance, self.active === utterance else { return }
            self.clear()
            self.failed = true
            self.showState()
        }
        watchdog?.cancel()
        watchdog = timeout
        DispatchQueue.main.asyncAfter(deadline: .now() + max(3, Double(text.count) * 0.5 + 2), execute: timeout)
        speaker.speak(utterance)
    }

    nonisolated func speechSynthesizer(_ synthesizer: AVSpeechSynthesizer, didFinish utterance: AVSpeechUtterance) {
        let id = ObjectIdentifier(utterance)
        Task { @MainActor [weak self] in
            if let self, let a = self.active, ObjectIdentifier(a) == id { self.next() }
        }
    }
}
