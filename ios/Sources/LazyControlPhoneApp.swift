import SwiftUI

@main struct LazyControlPhoneApp: App {
    @Environment(\.scenePhase) private var phase
    @State private var model: PhoneModel

    init() {
        _ = Speech.shared
        let demo = UserDefaults.standard.string(forKey: "demo").flatMap(Demo.init)
        let opener = EngineOpener(name: UIDevice.current.name, identities: IdentityStore(service: "\(Bundle.main.bundleIdentifier ?? "vn.veasy.lazycontrol").identity"))
        _model = State(initialValue: demo.map(PhoneModel.init(demo:)) ?? PhoneModel(opener: opener))
    }

    var body: some Scene {
        WindowGroup {
            RootView(model: model)
                .onChange(of: phase, initial: true) {
                    phase == .active ? model.becameActive() : model.leftScreen()
                }
        }
    }
}
