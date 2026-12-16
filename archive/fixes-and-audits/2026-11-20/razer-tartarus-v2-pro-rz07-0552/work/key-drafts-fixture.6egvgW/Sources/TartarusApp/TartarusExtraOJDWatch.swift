import Foundation

enum TartarusStickClickReading: Equatable {
    case pressed(Bool), detached

    static func read(_ data: Data) -> Self? {
        guard let sample = try? JSONDecoder().decode(Sample.self, from: data),
              sample.apiVersion == "openjoystickdriver/v1alpha3", sample.kind == "ControllerState",
              sample.connection.backend == "RawUSB", sample.connection.transport == "USB" else { return nil }
        guard sample.connection.isConnected else { return .detached }
        return .pressed(sample.pressed.contains("RightStickClick") || sample.pressed.contains("LeftStickClick"))
    }

    private struct Sample: Decodable {
        struct Connection: Decodable {
            let backend: String
            let transport: String
            let isConnected: Bool
        }
        let apiVersion: String
        let kind: String
        let connection: Connection
        let pressed: [String]
    }
}

@MainActor
final class TartarusExtraOJDWatch {
    enum Event {
        case reading(TartarusStickClickReading)
        case ended
    }

    private final class Stream: @unchecked Sendable {
        let process = Process()
        let pipe = Pipe()
        private var pending = Data()
        private var previous: TartarusStickClickReading?

        // Foundation calls each FileHandle's handler serially.
        func read(_ chunk: Data, onEvent: (TartarusStickClickReading) -> Void) {
            pending.append(chunk)
            while let end = pending.firstIndex(of: 0x0a) {
                let line = Data(pending[..<end])
                pending.removeSubrange(...end)
                guard line.count <= 16_384, let event = TartarusStickClickReading.read(line),
                      event != previous else { continue }
                previous = event
                onEvent(event)
            }
            if pending.count > 16_384 { pending.removeAll(keepingCapacity: false) }
        }

        func cancel() {
            pipe.fileHandleForReading.readabilityHandler = nil
            if process.isRunning { process.terminate() }
        }
    }

    private var stream: Stream?

    func start(duration: Int? = nil, onEvent: @escaping (Event) -> Void) -> Bool {
        stop()
        let url = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/TartarusAnalog/ojd")
        guard FileManager.default.isExecutableFile(atPath: url.path) else { return false }
        guard case .attached = TartarusUSBMonitor.current() else { return false }

        let stream = Stream()
        let process = stream.process
        process.executableURL = url
        var arguments = ["--json", "--no-input", "--no-color", "--timeout", "2", "controller", "watch", "1532:02eb"]
        if let duration { arguments += ["--duration", String(duration)] }
        process.arguments = arguments
        var environment = ProcessInfo.processInfo.environment
        environment["OJD_RUN_REPOSITORY_CLI"] = "1"
        process.environment = environment
        process.standardOutput = stream.pipe
        process.standardError = FileHandle.nullDevice
        // Update only on changed click state, not every new analog sample.
        stream.pipe.fileHandleForReading.readabilityHandler = { [weak self, weak stream] handle in
            let read = handle.availableData
            guard let stream, !read.isEmpty else {
                handle.readabilityHandler = nil
                return
            }
            stream.read(read) { event in
                DispatchQueue.main.async { [weak self, weak stream] in
                    guard let self, let stream, self.stream === stream else { return }
                    onEvent(.reading(event))
                }
            }
        }
        process.terminationHandler = { [weak self, weak stream] _ in
            DispatchQueue.main.async {
                guard let self, let stream, self.stream === stream else { return }
                // Let any final pipe readings complete before releasing active keys.
                self.stop()
                onEvent(.ended)
            }
        }
        do {
            try process.run()
            self.stream = stream
            return true
        } catch {
            stream.cancel()
            return false
        }
    }

    func stop() {
        let previous = stream
        stream = nil
        previous?.cancel()
    }
}
