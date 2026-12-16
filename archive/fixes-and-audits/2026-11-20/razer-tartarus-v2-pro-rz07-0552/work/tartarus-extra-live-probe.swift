import Foundation

@main
struct Probe {
    @MainActor
    static func main() {
        let observer = TartarusExtraHID()
        observer.onState = { state in print(state) }
        observer.onReport = { report in print(report) }
        observer.start()
        RunLoop.main.run(until: Date().addingTimeInterval(1))
        observer.stop()
    }
}
