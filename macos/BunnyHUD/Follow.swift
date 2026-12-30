import AppKit

@MainActor
final class HUDFollow: NSObject {
    static let shared = HUDFollow()
    private var timer: Timer?
    private var pending: DispatchWorkItem?
    private var moving = false

    func start() {
        let item = NSMenuItem(title: "ACT 悬浮窗归位", action: #selector(reset), keyEquivalent: "")
        item.target = self
        NSApp.windowsMenu?.insertItem(item, at: 0)
        NotificationCenter.default.addObserver(self, selector: #selector(changed),
            name: NSApplication.didChangeScreenParametersNotification, object: nil)
        let workspace = NSWorkspace.shared.notificationCenter
        for name in [NSWorkspace.activeSpaceDidChangeNotification, NSWorkspace.didWakeNotification] {
            workspace.addObserver(self, selector: #selector(changed), name: name, object: nil)
        }
        // Display events alone do not fire when only the game moves or resizes.
        timer = Timer.scheduledTimer(timeInterval: 1.5, target: self,
                                     selector: #selector(refresh), userInfo: nil, repeats: true)
        timer?.tolerance = 0.25
        changed()
    }

    @objc func changed() {
        pending?.cancel()
        let task = DispatchWorkItem { [weak self] in self?.refresh() }
        pending = task
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.25, execute: task)
    }

    @MainActor private struct Panel {
        let window: NSWindow
        let node: Node
        let role: OverlayRole
        var key: String { "FF14Window.v1." + node.identifier }

        init?(_ w: NSWindow) {
            guard let c = w.contentViewController as? WebViewController,
                  let n = c.node, let path = n.url?.path, let kind = OverlayRole(path: path),
                  n.hidden == false, n.fullscreen == false, !w.isMiniaturized,
                  w.isVisible, !w.inLiveResize else { return nil }
            window = w
            node = n
            role = kind
        }

        func remember(_ pref: HUDPlacement) {
            if let data = try? PropertyListEncoder().encode(pref) {
                UserDefaults.standard.set(data, forKey: key)
            }
        }

        func placement() -> HUDPlacement {
            if let data = UserDefaults.standard.data(forKey: key),
               let saved = try? PropertyListDecoder().decode(HUDPlacement.self, from: data) {
                return saved
            }
            let size = node.pos?.size ?? role.defaultSize
            let pref = HUDPlacement(size: size.width >= 150 && size.height >= 90 ? size : role.defaultSize)
            remember(pref)
            return pref
        }
    }

    // Only a deliberate drag, live resize or edit may replace a preferred size.
    // AppKit also sends move notifications while unplugging a display.
    func edited(_ window: NSWindow?, frame: CGRect? = nil) {
        guard !moving, let w = window, let panel = Panel(w), let area = GameWindow.area() else { return }
        let r = frame ?? w.frame
        guard r.width >= 150, r.height >= 90 else { return }
        panel.remember(HUDPlacement(size: r.size, origin: r.origin, in: HUDLayout.safeArea(area)))
        changed()
    }

    // Preview is local to the page. Do not inject combat data or call TTS.
    private func preview(_ p: Panel) {
        guard p.role == .alerts, let c = p.window.contentViewController as? WebViewController else { return }
        c.webView.evaluateJavaScript("""
            (() => {
                const target = document.querySelector('#popup-text-alert');
                if (!target || target.querySelector('.holder:not(:empty)')) return;
                document.getElementById('bunny-preview')?.remove();
                const label = document.createElement('span');
                label.id = 'bunny-preview';
                label.className = 'alert-text';
                label.textContent = '机制提示 · 位置预览';
                target.appendChild(label);
                setTimeout(() => label.remove(), 3000);
            })();
            """, completionHandler: nil)
    }

    @objc private func reset() {
        for p in NSApp.windows.compactMap(Panel.init) {
            p.remember(HUDPlacement(size: p.role.defaultSize))
        }
        refresh()
        NSApp.windows.compactMap(Panel.init).forEach(preview)
    }

    @objc private func refresh() {
        guard !moving, !NSApp.isHidden else { return }
        if NSApp.isActive && NSEvent.pressedMouseButtons & 1 != 0 { return }
        let panels = NSApp.windows.compactMap(Panel.init)
        guard !panels.isEmpty, let area = GameWindow.area() else { return }
        moving = true
        defer { moving = false }
        var stats: CGRect?
        for kind in [OverlayRole.dps, .alerts] {
            for p in panels where p.role == kind {
                let pref = p.placement()
                let w = p.window
                let r = HUDLayout.frame(kind, pref, in: area, stats: stats, interactive: p.node.clickable == true)
                if kind == .dps {
                    if pref.fraction == nil { stats = stats?.union(r) ?? r }
                    if let controller = w.contentViewController as? WebViewController {
                        let zoom = HUDLayout.skylineZoom(p.node.zoom ?? 1, width: r.width, custom: pref.fraction != nil)
                        if abs(controller.webView.pageZoom - zoom) > 0.001 { controller.webView.pageZoom = zoom }
                    }
                }
                if !w.collectionBehavior.contains(.fullScreenAuxiliary) {
                    w.collectionBehavior.insert(.fullScreenAuxiliary)
                }
                let old = w.frame
                if abs(old.minX - r.minX) < 1 && abs(old.minY - r.minY) < 1 &&
                   abs(old.width - r.width) < 1 && abs(old.height - r.height) < 1 { continue }
                w.setFrame(r, display: true, animate: false)
            }
        }
    }
}
