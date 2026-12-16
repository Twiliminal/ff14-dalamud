import Foundation

@main
enum ReadOnlyStatus {
    static func main() async {
        print("Exact USB mouse interface present:", NagaReceiverSettings.isAvailable())
        do {
            let current = try await NagaOnboard.read()
            print("Read", current.functions.count, "stored assignments and their active counterparts.")
        } catch {
            print(error.localizedDescription)
        }
    }
}
