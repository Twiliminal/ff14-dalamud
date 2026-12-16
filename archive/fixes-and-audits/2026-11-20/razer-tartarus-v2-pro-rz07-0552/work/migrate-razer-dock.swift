import Foundation

let domain = "com.apple.dock" as CFString
let key = "persistent-apps" as CFString
let bundleID = "local.tartarus.v2pro.arrows"
let oldPath = "/Applications/Tartarus 方向键.app"
let replacement = URL(fileURLWithPath: "/Applications/RAZER驱动.app", isDirectory: true)

enum MigrationError: Error {
    case invalidApplication, conflictingTile, preferenceChanged, synchronizationFailed
}

func tiles() -> [[String: Any]]? {
    CFPreferencesCopyAppValue(key, domain) as? [[String: Any]]
}

func path(_ tile: [String: Any]) -> String? {
    guard let data = tile["tile-data"] as? [String: Any],
          let fileData = data["file-data"] as? [String: Any],
          let raw = fileData["_CFURLString"] as? String
    else { return nil }
    return URL(string: raw)?.path
}

func migrate() throws {
    guard Bundle(url: replacement)?.bundleIdentifier == bundleID,
          let current = tiles()
    else { throw MigrationError.invalidApplication }
    let related = current.indices.filter { (current[$0]["tile-data"] as? [String: Any])?["bundle-identifier"] as? String == bundleID }
    guard let index = related.first else {
        print("No existing Dock tile.")
        return
    }
    guard related.count == 1, var data = current[index]["tile-data"] as? [String: Any] else {
        throw MigrationError.conflictingTile
    }
    if path(current[index]) == replacement.path {
        print("Dock tile already targets RAZER驱动.")
        return
    }
    guard path(current[index]) == oldPath else { throw MigrationError.conflictingTile }

    var updated = current
    data["file-label"] = "RAZER驱动"
    data["file-data"] = ["_CFURLString": replacement.absoluteString, "_CFURLStringType": 15]
    data["book"] = try replacement.bookmarkData(options: .minimalBookmark)
    data.removeValue(forKey: "file-mod-date")
    data.removeValue(forKey: "parent-mod-date")
    updated[index]["tile-data"] = data

    guard let latest = tiles(), (latest as NSArray).isEqual(to: current) else {
        throw MigrationError.preferenceChanged
    }
    CFPreferencesSetAppValue(key, updated as CFArray, domain)
    guard CFPreferencesAppSynchronize(domain),
          let actual = tiles(), (actual as NSArray).isEqual(to: updated)
    else { throw MigrationError.synchronizationFailed }
    print("Updated the existing Dock tile at position \(index + 1).")
}

try migrate()
