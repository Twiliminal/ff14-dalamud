final class LEDDevice {
    enum Effect { case off, staticColor(red: UInt8, green: UInt8, blue: UInt8) }
    func readBrightness() async throws -> UInt8 { 120 }
    func setBrightness(to: UInt8) async throws {}
    func setEffect(_ effect: Effect) async throws {}
}
