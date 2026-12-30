import Foundation

final class PhonePlatform: Platform {
    private let onChange: @Sendable () -> Void
    private let onClipboard: @Sendable (String) -> Void

    init(onChange: @escaping @Sendable () -> Void, onClipboard: @escaping @Sendable (String) -> Void) {
        self.onChange = onChange
        self.onClipboard = onClipboard
    }

    func changed() { onChange() }
    func setClipboard(text: String) { onClipboard(text) }
    func capture() {}
    func free(x: Double, y: Double) {}
    func play(played: Played, ticket: Ticket) {}
}

struct EngineOpener {
    let name: String
    let identities: IdentityStore

    func open(_ platform: PhonePlatform) throws -> Engine {
        let identity = try identities.identity()
        return try Engine(
            setup: Setup(
                folder: URL.applicationSupportDirectory.appending(path: "LazyControl").path(percentEncoded: false),
                name: name,
                kind: .phone,
                listen: "127.0.0.1:0",
                defaultSide: nil,
                certificate: identity.certificate,
                key: identity.key
            ),
            platform: platform
        )
    }
}
