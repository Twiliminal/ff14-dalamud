import Foundation

@main
struct LiveWineCheck {
    static func main() async {
        let result = await WineControllerProbe().sample()
        switch result {
        case .visible: print("FF14 Wine session sees a controller")
        case .missing(let pid): print("FF14 Wine session could not see a controller; its current game PID is \(pid)")
        case .unavailable: print("FF14 Wine read-only sample unavailable")
        }
    }
}
