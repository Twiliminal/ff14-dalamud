final class StickService {
    enum State: Equatable { case stopped, needsPermission, waitingForDevice, waitingForCenter, ready, failed(String) }
    var onChange: (() -> Void)?
    var state: State { .stopped }
    func start() {}
    func stop() {}
    func refreshPermission(request: Bool) {}
}
