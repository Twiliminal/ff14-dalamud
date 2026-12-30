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
        self == .alerts ? CGSize(width: 650, height: 480) : CGSize(width: 1060, height: 600)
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

    // Skyline uses fixed-width cards. Allow eight players and a separate LB card
    // at 90% Skyline scale, including the previous automatic 800-point layout.
    static func skylineZoom(_ zoom: CGFloat, width: CGFloat, custom: Bool) -> CGFloat {
        custom ? zoom : min(zoom, width / OverlayRole.dps.defaultSize.width)
    }

    static func frame(_ role: OverlayRole, _ pref: HUDPlacement, in area: CGRect,
                      stats: CGRect? = nil, interactive: Bool = false) -> CGRect {
        let b = safeArea(area)
        let automatic = pref.fraction == nil
        let autoStats = role == .dps && automatic
        let wanted = autoStats ? max(role.defaultSize.width, pref.size.width) : pref.size.width
        var w = min(b.width, max(1, wanted))
        var h = min(b.height, max(1, pref.size.height))
        let gap: CGFloat = 12
        let x, y: CGFloat
        if let f = pref.fraction {
            x = b.minX + f.x * (b.width - w)
            y = b.minY + f.y * (b.height - h)
        } else if role == .dps {
            // On a laptop, keep the passive stats strip above the mechanic text.
            // Allow the full settings panel when mouse interaction is enabled.
            if !interactive && b.width - w - gap < OverlayRole.alerts.defaultSize.width {
                h = min(h, 132, floor(b.height * 0.45))
            }
            x = b.maxX - w
            y = b.maxY - h
        } else {
            var right = b.maxX
            var top = area.maxY - floor(area.height * 0.15)
            if let stats {
                if stats.minX - gap - b.minX >= w {
                    right = stats.minX - gap
                } else if stats.minY - gap > b.minY {
                    top = min(top, stats.minY - gap)
                    h = min(h, max(1, top - b.minY))
                } else if stats.minX - gap > b.minX {
                    right = stats.minX - gap
                    w = min(w, right - b.minX)
                }
            }
            x = min(b.midX - w / 2, right - w)
            y = top - h
        }
        return CGRect(x: max(b.minX, min(x.rounded(), b.maxX - w)),
                      y: max(b.minY, min(y.rounded(), b.maxY - h)), width: w, height: h)
    }
}
