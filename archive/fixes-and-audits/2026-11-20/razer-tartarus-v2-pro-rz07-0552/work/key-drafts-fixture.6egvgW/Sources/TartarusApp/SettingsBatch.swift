import Foundation

@MainActor
enum SettingsBatch {
    struct Change {
        let title: String
        var confirmation: String? = nil
        let apply: @MainActor () async throws -> String?
    }

    struct Outcome: Identifiable, Equatable {
        enum Status: Equatable {
            case applied
            case notice(String)
            case failed(String)
        }

        let title: String
        let status: Status
        var id: String { title }
    }

    struct Progress: Equatable {
        let title: String
        let position: Int
        let total: Int
    }

    static func run(_ changes: [Change], progress: (Progress) -> Void) async -> [Outcome] {
        var results: [Outcome] = []
        for (index, change) in changes.enumerated() {
            progress(Progress(title: change.title, position: index + 1, total: changes.count))
            do {
                let note = try await change.apply()
                results.append(Outcome(title: change.title, status: note.map(Outcome.Status.notice) ?? .applied))
            } catch {
                results.append(Outcome(title: change.title, status: .failed(error.localizedDescription)))
            }
        }
        return results
    }
}
