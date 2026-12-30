import SwiftUI

@main
struct LazyControlApp: SwiftUI.App {
    @NSApplicationDelegateAdaptor private var delegate: Delegate
    @State private var model = Start.model

    var body: some Scene {
        Window("Lazy Control", id: "main") { MainWindow(model: model) }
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
        Section("Đang kết nối") {
            Text(model.connected.isEmpty ? "Không có thiết bị nào" : model.connected.map(\.name).joined(separator: ", "))
        }
        Section("Ai đang điều khiển") { Text(Words.control(model.snapshot)) }
        Divider()
        Button("Lấy lại chuột phím  \(Shortcut.text(model.snapshot.options))", action: model.comeHome).disabled(!model.isBusy)
        Button("Mở cửa sổ") {
            openWindow(id: "main")
            NSApp.activate()
        }
        Divider()
        Button("Thoát Lazy Control") { NSApp.terminate(nil) }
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
        if shots != nil { return Shots.model(.devices) }
        var folder = URL.applicationSupportDirectory.appending(path: "Lazy Control")
        #if TRIAL
        let given = ProcessInfo.processInfo.environment
        if let other = given["LAZY_FOLDER"] { folder = URL(filePath: other) }
        if let listen = given["LAZY_LISTEN"] { UserDefaults.standard.set(listen, forKey: "listen") }
        #endif
        return Model(folder: folder, listen: UserDefaults.standard.string(forKey: "listen") ?? "0.0.0.0:48610")
    }()
}
