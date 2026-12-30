import Foundation
import CoreGraphics

enum OverlayRole {
    case alerts, dps

    init?(path: String) {
        let s = path.lowercased()
        if s.contains("/raidboss/raidboss.html") { self = .alerts }
        else if URL(string: s)?.host == "skyline.dsrkafuu.net" { self = .dps }
        else { return nil }
    }

    var defaultSize: CGSize {
        self == .alerts ? CGSize(width: 650, height: 480) : CGSize(width: 800, height: 600)
    }
}

struct HUDPlacement: Codable {
    var size: CGSize
    var fraction: CGPoint?

    init(size: CGSize, origin: CGPoint? = nil, in bounds: CGRect = .zero) {
        self.size = size
        if let p = origin {
            fraction = CGPoint(x: (p.x - bounds.minX) / max(1, bounds.width - size.width),
                               y: (p.y - bounds.minY) / max(1, bounds.height - size.height))
        }
    }
}

enum HUDLayout {
    // CGWindow uses the primary display's top left. NSWindow uses its bottom left.
    static func gameArea(cg: CGRect, primaryTop: CGFloat, displays: [CGRect]) -> CGRect? {
        let game = CGRect(x: cg.minX, y: primaryTop - cg.maxY, width: cg.width, height: cg.height)
        return displays.map { $0.intersection(game) }
            .filter { $0.width >= 320 && $0.height >= 180 }
            .max { $0.width * $0.height < $1.width * $1.height }
    }

    static func safeArea(_ r: CGRect) -> CGRect {
        let inset = min(16, floor(min(r.width, r.height) / 20))
        return r.insetBy(dx: inset, dy: inset)
    }

    static func frame(_ role: OverlayRole, _ pref: HUDPlacement, in area: CGRect,
                      dpsLeft: CGFloat? = nil) -> CGRect {
        let b = safeArea(area)
        let custom = pref.fraction != nil
        let widthLimit = role == .dps && !custom ? floor(b.width * 0.34) : b.width
        let right = min(b.maxX, (dpsLeft ?? b.maxX + 12) - 12)
        let defaultWidth = role == .alerts && !custom ? max(1, right - b.minX) : widthLimit
        let w = min(defaultWidth, max(1, pref.size.width))
        let h = min(b.height, max(1, pref.size.height))
        let x, y: CGFloat
        if let f = pref.fraction {
            x = b.minX + f.x * (b.width - w)
            y = b.minY + f.y * (b.height - h)
        } else if role == .dps {
            x = b.maxX - w
            y = b.maxY - h
        } else {
            x = min(b.midX - w / 2, right - w)
            y = area.maxY - floor(area.height * 0.15) - h
        }
        return CGRect(x: max(b.minX, min(x.rounded(), b.maxX - w)),
                      y: max(b.minY, min(y.rounded(), b.maxY - h)), width: w, height: h)
    }
}
