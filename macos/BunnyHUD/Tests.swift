import Foundation
import CoreGraphics

@main struct LayoutTests {
    static func main() {
        let left = CGRect(x: -1440, y: -601, width: 1440, height: 2560)
        let main = CGRect(x: 0, y: 52, width: 2560, height: 1358)
        let top = CGRect(x: 0, y: 1440, width: 1728, height: 1040)
        let bottom = CGRect(x: 0, y: -1080, width: 1920, height: 1080)
        let screens = [main, left, top, bottom]
        for r in screens {
            let cg = CGRect(x: r.minX, y: 1440 - r.maxY, width: r.width, height: r.height)
            precondition(HUDLayout.gameArea(cg: cg, primaryTop: 1440, displays: screens) == r)
        }
        let game = CGRect(x: 2, y: 33, width: 2558, height: 1354)
        let current = HUDLayout.gameArea(cg: game, primaryTop: 1440, displays: screens)!
        precondition(current == CGRect(x: 2, y: 53, width: 2558, height: 1354))
        let split = CGRect(x: -900, y: 100, width: 1400, height: 900)
        precondition(HUDLayout.gameArea(cg: split, primaryTop: 1440, displays: screens)?.width == 900)
        precondition(HUDLayout.gameArea(cg: split, primaryTop: 1440, displays: [main])?.width == 500)
        precondition(HUDLayout.gameArea(cg: split, primaryTop: 1440, displays: []) == nil)
        let laptop = CGRect(x: 0, y: 42, width: 1512, height: 902)
        let alerts = HUDPlacement(size: OverlayRole.alerts.defaultSize)
        let dps = HUDPlacement(size: OverlayRole.dps.defaultSize)
        let custom = HUDPlacement(size: CGSize(width: 610, height: 430),
                                  origin: CGPoint(x: -2000, y: 5000), in: main)
        let originals = HUDLayout.frame(.dps, dps, in: current)
        precondition(originals.size == dps.size)
        let old = HUDPlacement(size: CGSize(width: 800, height: 600))
        precondition(HUDLayout.frame(.dps, old, in: current).width == 1060)
        precondition(HUDLayout.frame(.dps, old, in: laptop).width == 1060)
        precondition(HUDLayout.frame(.dps, old, in: left).width == 1060)
        let dragged = HUDPlacement(size: old.size, origin: .zero, in: main)
        precondition(HUDLayout.frame(.dps, dragged, in: main).size == old.size)
        precondition(HUDLayout.frame(.dps, dps, in: laptop, interactive: true).height == dps.size.height)
        precondition(HUDLayout.skylineZoom(1, width: 1060, custom: false) == 1)
        precondition(HUDLayout.skylineZoom(1, width: 800, custom: true) == 1)
        var count = 0
        var sizes = [main, left, top, bottom, current, laptop, current]
        for i in 0...50 {
            let w = CGFloat(320 + 75 * i)
            let h = CGFloat(180 + 33 * i)
            sizes.append(CGRect(x: -123.5, y: -20, width: w, height: h))
        }
        for bounds in sizes {
            let stats = HUDLayout.frame(.dps, dps, in: bounds)
            let text = HUDLayout.frame(.alerts, alerts, in: bounds, stats: stats)
            precondition(bounds.contains(stats) && bounds.contains(text))
            precondition(!stats.intersects(text))
            let zoom = HUDLayout.skylineZoom(1, width: stats.width, custom: false)
            precondition(stats.width / zoom >= 1059.9)
            if bounds.width >= 1280 && bounds.height >= 800 { precondition(text.size == alerts.size) }
            precondition(bounds.contains(HUDLayout.frame(.alerts, custom, in: bounds)))
            precondition(text.width > 0 && stats.width > 0)
            count += 1
        }
        precondition(HUDLayout.frame(.dps, dps, in: current) == originals)
        precondition(OverlayRole(path: "https://overlayplugin.github.io/cactbot/ui/raidboss/raidboss.html") == .alerts)
        precondition(OverlayRole(path: "https://skyline.dsrkafuu.net/") == .dps)
        precondition(OverlayRole(path: "https://example.com/other") == nil)
        let base = "https://overlayplugin.github.io/cactbot/ui/raidboss/raidboss.html"
        let ws = "?OVERLAY_WS=ws://127.0.0.1:10501/ws"
        let local = base + ws
        precondition(LocalVoice.allowed(URL(string: local + "&forceTTS=1")))
        precondition(LocalVoice.allowed(URL(string: base + "?OVERLAY_WS=ws://localhost:10501/ws")))
        precondition(!LocalVoice.allowed(URL(string: base)))
        precondition(!LocalVoice.allowed(URL(string: local + "&remote=1")))
        precondition(!LocalVoice.allowed(URL(string: base + "?OVERLAY_WS=wss://example.com/ws")))
        precondition(!LocalVoice.allowed(URL(string: local.replacingOccurrences(of: "github.io", with: "github.io.example.com"))))
        precondition(!LocalVoice.allowed(URL(string: "https://skyline.dsrkafuu.net/" + ws)))
        precondition(!LocalVoice.allowed(URL(string: local.replacingOccurrences(of: "https:", with: "http:"))))
        print("语音来源检查通过")
        print("布局测试通过，检查了 \(count) 组区域和多屏坐标转换")
    }
}
