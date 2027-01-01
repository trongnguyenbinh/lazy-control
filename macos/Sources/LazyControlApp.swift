import SwiftUI

@main
struct LazyControlApp: SwiftUI.App {
    @NSApplicationDelegateAdaptor private var delegate: Delegate
    @State private var model = Start.model

    var body: some Scene {
        Window("Lazy Control", id: "main") { MainWindow(model: model) }
            .windowStyle(.hiddenTitleBar)
            .defaultSize(width: 1000, height: 720)
        MenuBarExtra {
            MenuItems(model: model)
        } label: {
            Image(nsImage: Brand.menu(isBusy: model.isBusy))
                .accessibilityLabel(model.isBusy ? "Lazy Control, \(Words.control(model.snapshot))" : "Lazy Control")
        }
    }
}

struct MenuItems: SwiftUI.View {
    let model: Model
    @Environment(\.openWindow) private var openWindow

    var body: some SwiftUI.View {
        Section(t("control.connected")) {
            Text(model.connected.isEmpty ? t("control.nobody") : model.connected.map(\.name).joined(separator: ", "))
        }
        Section(t("control.who")) { Text(Words.control(model.snapshot)) }
        Divider()
        Button(t("control.takeBackKeys", Shortcut.text(model.snapshot.options)), action: model.comeHome).disabled(!model.isBusy)
        Button(t("do.openWindow")) {
            openWindow(id: "main")
            NSApp.activate()
        }
        Divider()
        Button(t("do.quit")) { NSApp.terminate(nil) }
    }
}

final class Delegate: NSObject, NSApplicationDelegate {
    func applicationDidFinishLaunching(_: Notification) {
        if let folder = Start.shots { Shots.write(to: folder) }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_: NSApplication) -> Bool { false }

    func applicationWillTerminate(_: Notification) { Start.model.close() }
}

@MainActor
enum Start {
    static let shots = UserDefaults.standard.string(forKey: "shots").map { URL(filePath: $0) }

    static let model: Model = {
        _ = Speech.shared
        if shots != nil { return Shots.model(.home) }
        var folder = URL.applicationSupportDirectory.appending(path: "Lazy Control")
        #if TRIAL
        let given = ProcessInfo.processInfo.environment
        if let other = given["LAZY_FOLDER"] { folder = URL(filePath: other) }
        if let listen = given["LAZY_LISTEN"] { UserDefaults.standard.set(listen, forKey: "listen") }
        #endif
        return Model(folder: folder, listen: UserDefaults.standard.string(forKey: "listen") ?? "0.0.0.0:48610")
    }()
}
