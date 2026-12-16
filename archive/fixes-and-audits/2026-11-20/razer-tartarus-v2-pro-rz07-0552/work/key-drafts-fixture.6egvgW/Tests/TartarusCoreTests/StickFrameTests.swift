import TartarusCore
import XCTest

final class StickFrameTests: XCTestCase {
    // USB#0 endpoint 0x81 reports captured on RZ07-0552 (1532:02eb, revision 0x0101).
    private let up = "00 14 00 00 00 00 00 00 00 00 ff 7f e4 ff 00 00 00 00 00 00"
    private let down = "00 14 00 00 00 00 00 00 00 00 00 80 e4 ff 00 00 00 00 00 00"
    private let left = "00 14 00 00 00 00 00 00 00 00 d7 0b ff 7f 00 00 00 00 00 00"
    private let right = "00 14 00 00 00 00 00 00 00 00 2f 04 00 80 00 00 00 00 00 00"
    private let upLeft = "00 14 00 00 00 00 00 00 00 00 cd 57 64 77 00 00 00 00 00 00"
    private let center = "00 14 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00"

    func testCapturedFramesDecodeLittleEndianSignedRightStick() throws {
        let cases: [(String, Int16, Int16)] = [
            (up, 32_767, -28),
            (down, -32_768, -28),
            (left, 3_031, 32_767),
            (right, 1_071, -32_768),
            (upLeft, 22_477, 30_564),
            (center, 0, 0)
        ]
        for (hex, x, y) in cases {
            let frame = try makeFrame(hex)
            XCTAssertEqual(frame.rightX, x)
            XCTAssertEqual(frame.rightY, y)
            XCTAssertEqual(frame.leftX, 0)
            XCTAssertEqual(frame.leftY, 0)
            XCTAssertEqual(frame.buttons, 0)
        }
    }

    func testCapturedOrientationMapsCardinalsDiagonalAndRelease() throws {
        var mapper = try Mapper(profile: Profile(name: "USB fixture", layers: ["base": [:]], joystick: JoystickConfig()))
        let cases: [(String, [Key])] = [
            (up, [.w]), (down, [.s]), (left, [.a]), (right, [.d]), (upLeft, [.w, .a])
        ]
        let neutral = try makeFrame(center).position()
        for (hex, keys) in cases {
            let position = try makeFrame(hex).position()
            XCTAssertEqual(mapper.joystick(x: position.x, y: position.y), keys.map { KeyEvent(key: $0, pressed: true) })
            XCTAssertTrue(mapper.joystick(x: position.x, y: position.y).isEmpty)
            XCTAssertEqual(mapper.joystick(x: neutral.x, y: neutral.y), keys.reversed().map { KeyEvent(key: $0, pressed: false) })
        }
    }

    func testReportSizeAndHeaderMustMatchCapture() throws {
        let frame = try bytes(center)
        XCTAssertNil(StickFrame(bytes: Array(frame.dropLast())))
        XCTAssertNil(StickFrame(bytes: frame + [0]))
        var wrongType = frame
        wrongType[0] = 1
        XCTAssertNil(StickFrame(bytes: wrongType))
        var wrongSize = frame
        wrongSize[1] = 32
        XCTAssertNil(StickFrame(bytes: wrongSize))
    }

    private func makeFrame(_ text: String) throws -> StickFrame {
        try XCTUnwrap(StickFrame(bytes: bytes(text)))
    }

    private func bytes(_ text: String) throws -> [UInt8] {
        try text.split(separator: " ").map { try XCTUnwrap(UInt8($0, radix: 16)) }
    }
}
