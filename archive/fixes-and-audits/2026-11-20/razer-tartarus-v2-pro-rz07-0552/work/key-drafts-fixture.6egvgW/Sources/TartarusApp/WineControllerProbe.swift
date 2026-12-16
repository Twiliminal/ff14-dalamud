import Darwin
import Foundation

struct WineControllerProbe: Sendable {
    enum Result: Equatable, Sendable {
        case visible
        case missing(gamePID: Int32)
        case unavailable
    }

    private struct ProcessIdentity: Equatable {
        let pid: Int32
        let startSeconds: UInt64
        let startMicroseconds: UInt64

        init?(pid: Int32) {
            var info = proc_bsdinfo()
            let size = Int32(MemoryLayout<proc_bsdinfo>.stride)
            guard proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, &info, size) == size,
                  info.pbi_uid == getuid(), info.pbi_status != UInt32(SZOMB) else { return nil }
            self.pid = pid
            startSeconds = info.pbi_start_tvsec
            startMicroseconds = info.pbi_start_tvusec
        }

        var isCurrent: Bool { Self(pid: pid) == self }
    }

    private struct RunningWine {
        let game: ProcessIdentity
        let server: ProcessIdentity
        let launcher: URL
        let runtimeOptions: [String: String]

        var isCurrent: Bool { game.isCurrent && server.isCurrent }
    }

    private static let runtimeOptions = ["WINEESYNC", "WINEFSYNC", "WINEMSYNC", "WINEARCH"]
    private static let allowedEnvironment = Set(runtimeOptions + ["WINEPREFIX"])
    private static let home = FileManager.default.homeDirectoryForCurrentUser
    private static let xivHome = home.appendingPathComponent(".xlcore_cn", isDirectory: true)
    private static let winePrefix = xivHome.appendingPathComponent("wineprefix", isDirectory: true)
    private static let wineBuilds = xivHome.appendingPathComponent("compatibilitytool", isDirectory: true)
    private static let gameCommand = windowsPath(home.appendingPathComponent("ff14/game/ffxiv_dx11.exe"))

    func sample() async -> Result {
        await Task.detached(priority: .utility) { Self.sampleSynchronously() }.value
    }

    static func isCurrentGame(_ pid: Int32) -> Bool {
        guard let wine = runningWine(), wine.game.pid == pid else { return false }
        return wine.isCurrent
    }

    private static func sampleSynchronously() -> Result {
        guard let resources = Bundle.main.resourceURL?.appendingPathComponent("WineControllerProbe", isDirectory: true)
        else { return .unavailable }
        let probe = resources.appendingPathComponent("TartarusWineProbe.dll")
        let runtimeConfig = resources.appendingPathComponent("TartarusWineProbe.runtimeconfig.json")
        let dotnet = xivHome.appendingPathComponent("runtime/dotnet.exe")
        let files = FileManager.default
        guard files.isReadableFile(atPath: probe.path), files.isReadableFile(atPath: runtimeConfig.path),
              files.isReadableFile(atPath: dotnet.path), let wine = runningWine() else { return .unavailable }

        var env = wine.runtimeOptions
        env["HOME"] = home.path
        env["LANG"] = "en_US"
        env["WINEPREFIX"] = winePrefix.path
        env["WINEDEBUG"] = "-all"
        guard wine.isCurrent,
              let result = run(wine.launcher, [windowsPath(dotnet), windowsPath(probe)],
                               environment: env, timeout: 4),
              wine.isCurrent else { return .unavailable }
        switch result.trimmingCharacters(in: .whitespacesAndNewlines) {
        case "tartarus-probe:v1 visible":
            return .visible
        case "tartarus-probe:v1 missing":
            return .missing(gamePID: wine.game.pid)
        default:
            return .unavailable
        }
    }

    private static func runningWine() -> RunningWine? {
        guard let processes = run(URL(fileURLWithPath: "/bin/ps"), ["-ww", "-A", "-o", "pid=,comm="], timeout: 1)
        else { return nil }
        var games: [(ProcessIdentity, [String: String])] = []
        var servers: [(ProcessIdentity, URL)] = []
        let trustedRoot = wineBuilds.standardizedFileURL.resolvingSymlinksInPath().path + "/"
        for line in processes.split(whereSeparator: \.isNewline) {
            let fields = line.split(maxSplits: 1, whereSeparator: \.isWhitespace)
            guard fields.count == 2, let pid = Int32(fields[0]) else { continue }
            let command = String(fields[1])
            if isGameCommand(command), let process = ProcessIdentity(pid: pid) {
                let env = environment(for: pid)
                guard hasExpectedPrefix(env) else { continue }
                games.append((process, Dictionary(uniqueKeysWithValues: runtimeOptions.compactMap { key in
                    env[key].map { (key, $0) }
                })))
                continue
            }
            guard command.hasSuffix("/wineserver"), let process = ProcessIdentity(pid: pid) else { continue }
            let server = URL(fileURLWithPath: command).standardizedFileURL.resolvingSymlinksInPath()
            guard server.path.hasPrefix(trustedRoot), hasExpectedPrefix(environment(for: pid)) else { continue }
            let launcher = server.deletingLastPathComponent().appendingPathComponent("wine64")
            guard FileManager.default.isExecutableFile(atPath: launcher.path) else { continue }
            servers.append((process, launcher))
        }
        guard games.count == 1, servers.count == 1, let (game, options) = games.first,
              let (server, launcher) = servers.first else { return nil }
        return RunningWine(game: game, server: server, launcher: launcher, runtimeOptions: options)
    }

    private static func hasExpectedPrefix(_ env: [String: String]) -> Bool {
        guard let path = env["WINEPREFIX"], path.hasPrefix("/") else { return false }
        return URL(fileURLWithPath: path).standardizedFileURL.resolvingSymlinksInPath().path
            == winePrefix.standardizedFileURL.resolvingSymlinksInPath().path
    }

    private static func isGameCommand(_ command: String) -> Bool {
        command.caseInsensitiveCompare(gameCommand) == .orderedSame
    }

    private static func windowsPath(_ url: URL) -> String {
        "Z:" + url.path.replacingOccurrences(of: "/", with: "\\")
    }

    private static func environment(for pid: Int32) -> [String: String] {
        var mib: [Int32] = [CTL_KERN, KERN_PROCARGS2, pid]
        var size = 0
        guard sysctl(&mib, 3, nil, &size, nil, 0) == 0,
              size > MemoryLayout<Int32>.size, size <= 2_000_000 else { return [:] }
        var raw = [UInt8](repeating: 0, count: size)
        guard sysctl(&mib, 3, &raw, &size, nil, 0) == 0 else { return [:] }
        let count = raw.withUnsafeBytes { Int($0.loadUnaligned(as: Int32.self)) }
        guard count >= 0, count < size else { return [:] }
        var index = MemoryLayout<Int32>.size
        while index < size && raw[index] != 0 { index += 1 } // Executable path.
        while index < size && raw[index] == 0 { index += 1 }
        for _ in 0..<count {
            while index < size && raw[index] != 0 { index += 1 }
            guard index < size else { return [:] }
            index += 1
        }
        var result: [String: String] = [:]
        while index < size && raw[index] != 0 {
            let start = index
            while index < size && raw[index] != 0 { index += 1 }
            let item = raw[start..<index]
            if let separator = item.firstIndex(of: UInt8(ascii: "=")),
               let key = String(bytes: item[..<separator], encoding: .utf8), allowedEnvironment.contains(key) {
                result[key] = String(bytes: item[(separator + 1)...], encoding: .utf8)
            }
            index += 1
        }
        return result
    }

    private static func run(_ executable: URL, _ arguments: [String],
                            environment: [String: String]? = nil, timeout: Double) -> String? {
        let process = Process()
        let pipe = Pipe()
        process.executableURL = executable
        process.arguments = arguments
        process.environment = environment
        process.standardInput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        process.standardOutput = pipe

        let fd = pipe.fileHandleForReading.fileDescriptor
        let flags = fcntl(fd, F_GETFL)
        guard flags >= 0, fcntl(fd, F_SETFL, flags | O_NONBLOCK) == 0 else { return nil }
        do { try process.run() } catch { return nil }
        defer {
            // The launched PID is the probe process only, never the game or its server.
            if process.isRunning {
                process.terminate()
                for _ in 0..<5 where process.isRunning {
                    Thread.sleep(forTimeInterval: 0.02)
                }
                if process.isRunning { _ = kill(process.processIdentifier, SIGKILL) }
            }
        }

        var output = Data()
        var buffer = [UInt8](repeating: 0, count: 8192)
        let deadline = ProcessInfo.processInfo.systemUptime + timeout
        repeat {
            let length = Darwin.read(fd, &buffer, buffer.count)
            if length > 0 {
                output.append(contentsOf: buffer.prefix(length))
                if output.count > 256_000 { return nil }
                continue
            }
            if length < 0 && errno == EINTR { continue }
            if !process.isRunning {
                guard process.terminationStatus == 0 else { return nil }
                return String(data: output, encoding: .utf8)
            }
            Thread.sleep(forTimeInterval: 0.02)
        } while ProcessInfo.processInfo.systemUptime < deadline
        return nil
    }
}
