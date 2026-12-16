import Foundation
@main
struct Check {
    static func main() async throws {
        let c = OJDController(executable: URL(fileURLWithPath: "/Applications/RAZER驱动.app/Contents/Helpers/ojd"))
        let s = await c.inspect()
        print(s.detail)
        print("analogReady=\(s.analogReady) published=\(s.virtualPublished) quickStop=\(s.quickStop) session=\(s.sessionID ?? "-")")
        if !s.analogReady || !s.virtualPublished || (s.quickStop != CommandLine.arguments.contains("--quick")) { exit(2) }
    }
}
