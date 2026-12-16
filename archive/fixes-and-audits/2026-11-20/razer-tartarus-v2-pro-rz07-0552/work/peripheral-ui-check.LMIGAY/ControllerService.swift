@MainActor
final class ControllerService {
    enum Mode: String { case analog, arrows }
    struct State: Equatable {
        var title: String
        var detail: String
        var action: String
        var actionEnabled: Bool
    }
    var mode: Mode { .analog }
    var state: State { .init(title: "", detail: "", action: "", actionEnabled: false) }
    var onChange: (() -> Void)?
    func start() {}
    func stop() {}
    func selectMode(_ mode: Mode) {}
    func performPrimaryAction() {}
}

extension ControllerService {
    var isChangingMode: Bool { false }
    func refresh() {}
    func waitForTransition() async {}
}
