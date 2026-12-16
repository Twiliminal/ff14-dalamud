import Foundation

@main
struct Probe {
    @MainActor
    static func main() {
        let pins = NagaInput.pins
        let expected = (1...9).map(String.init) + ["0", "hyphen", "equal_sign"]
        precondition(pins.count == 19)
        precondition(pins.map(\.id) == Array(1...19))
        precondition(pins.prefix(12).compactMap { $0.source?["key_code"] } == expected)
        precondition(pins[12...15].allSatisfy { $0.source == nil })
        precondition(pins.suffix(3).compactMap { $0.source?["pointing_button"] } == ["button3", "button1", "button2"])
        let thumb = NagaInput.Usage(page: 0x07, code: 0x1e)
        let click = NagaInput.Usage(page: 0x09, code: 3)
        let scroll = NagaInput.Usage(page: 0x0c, code: 0x238)
        let media = NagaInput.Usage(page: 0x0c, code: 0xe2)
        let customKey = NagaInput.Usage(page: 0x07, code: 0x6b)
        let movement = NagaInput.Usage(page: 1, code: 0x30)
        func event(_ usage: NagaInput.Usage, _ value: Int = 1, relative: Bool = false) -> NagaInput.CapturedInput? {
            NagaInput.capturedInput(transport: .bluetooth, usage: usage, value: value, isRelative: relative)
        }
        precondition(event(thumb)?.source == ["key_code": "1"])
        precondition(event(thumb, 0) == nil)
        precondition(event(click)?.source == ["pointing_button": "button3"])
        precondition(event(scroll, -1, relative: true)?.title == "向左横向滚动")
        precondition(event(scroll, 5, relative: true)?.source == nil)
        precondition(event(media)?.source == ["consumer_key_code": "mute"])
        precondition(event(customKey)?.source == ["key_code": "usage:107"])
        precondition(event(movement, 1, relative: true) == nil)
        let descriptor = NagaInput.Endpoint(id: 3, transport: .receiver, primaryUsage: nil, declaredInputs: [thumb])
        let descriptorSnapshot = NagaInput.Snapshot(endpoints: [descriptor])
        precondition(descriptorSnapshot.supports(pins[0]))
        precondition(!descriptorSnapshot.supports(pins[1]))
        let snapshot = NagaInput.snapshot()
        for endpoint in snapshot.endpoints {
            print(endpoint.transport, endpoint.id, endpoint.primaryUsage as Any, endpoint.declaredInputs.count)
            let pageCounts = Dictionary(grouping: endpoint.declaredInputs, by: \.page).mapValues(\.count)
            print("pages", pageCounts.sorted { $0.key < $1.key })
        }
        print("declared pins", pins.filter(snapshot.supports).map(\.id))
        let capture = NagaInput.Capture()
        print("capture status", capture.start { _ in })
        capture.stop()
        print("inventory, descriptors, and event normalization checks passed")
    }
}
