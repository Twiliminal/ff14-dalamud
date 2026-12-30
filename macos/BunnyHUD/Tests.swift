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
        var count = 0
        var sizes = [main, left, top, bottom, current, laptop, current]
        for i in 0...50 {
            let w = CGFloat(320 + 75 * i)
            let h = CGFloat(180 + 33 * i)
            sizes.append(CGRect(x: -123.5, y: -20, width: w, height: h))
        }
        for bounds in sizes {
            let stats = HUDLayout.frame(.dps, dps, in: bounds)
            let text = HUDLayout.frame(.alerts, alerts, in: bounds, dpsLeft: stats.minX)
            precondition(bounds.contains(stats) && bounds.contains(text))
            precondition(!stats.intersects(text))
            precondition(bounds.contains(HUDLayout.frame(.alerts, custom, in: bounds)))
            precondition(text.width > 0 && stats.width > 0)
            count += 1
        }
        precondition(HUDLayout.frame(.dps, dps, in: current) == originals)
        precondition(OverlayRole(path: "https://overlayplugin.github.io/cactbot/ui/raidboss/raidboss.html") == .alerts)
        precondition(OverlayRole(path: "https://skyline.dsrkafuu.net/") == .dps)
        precondition(OverlayRole(path: "https://example.com/other") == nil)
        print("布局测试通过，检查了 \(count) 组区域和多屏坐标转换")
    }
}
