import Foundation
@main
struct Check {
    static func main() async throws {
        let c = OJDController(executable: URL(fileURLWithPath: "/Applications/RAZER驱动.app/Contents/Helpers/ojd"))
        var s = await c.inspect()
        guard s.sessionID == "E-Yfm0wVh2yHsRiROq", s.quickStop, s.canRestore else { exit(3) }
        if !s.analogReady && !s.virtualPublished && s.publicationReason == "NoInputYet" {
            do { s = try await c.restoreAnalog() } catch { print(error.localizedDescription); exit(4) }
        }
        print(s.detail)
        print("analogReady=\(s.analogReady) published=\(s.virtualPublished) quickStop=\(s.quickStop) session=\(s.sessionID ?? "-")")
        if !s.analogReady || !s.virtualPublished || (s.quickStop != CommandLine.arguments.contains("--quick")) { exit(2) }
    }
}
