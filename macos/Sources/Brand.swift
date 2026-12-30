import AppKit

@MainActor
enum Brand {
    static let logo = Bundle.main.image(forResource: "Logo")
    private static let calm = template("menu")
    private static let busy = template("menu-busy")

    static func menu(isBusy: Bool) -> NSImage { (isBusy ? busy : calm) ?? NSImage(systemSymbolName: "display", accessibilityDescription: nil)! }

    private static func template(_ name: String) -> NSImage? {
        let image = Bundle.main.image(forResource: name)
        image?.isTemplate = true
        image?.size = NSSize(width: 18, height: 18)
        return image
    }
}
