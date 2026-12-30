import SwiftUI

struct DeviceMap: SwiftUI.View {
    let own: String
    let device: DeviceView
    let put: (Side) -> Void
    @State private var offset = CGSize.zero
    @FocusState private var isFocused: Bool

    private static let cell = CGSize(width: 150, height: 94)
    private static let gap: CGFloat = 12

    var body: some SwiftUI.View {
        Grid(horizontalSpacing: Self.gap, verticalSpacing: Self.gap) {
            GridRow { empty; slot(.top); empty }
            GridRow {
                slot(.left)
                screen(own, "máy này", "laptopcomputer", Theme.control)
                slot(.right)
            }
        }
        .frame(maxWidth: .infinity)
        .focusable()
        .focused($isFocused)
        .onMoveCommand { direction in
            switch direction {
            case .left: put(.left)
            case .right: put(.right)
            case .up: put(.top)
            default: break
            }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(device.name) ở bên \(words(device.side)) \(own)")
        .accessibilityAction(named: "Đặt bên trái") { put(.left) }
        .accessibilityAction(named: "Đặt phía trên") { put(.top) }
        .accessibilityAction(named: "Đặt bên phải") { put(.right) }
    }

    private var empty: some SwiftUI.View { Color.clear.frame(width: Self.cell.width, height: Self.cell.height) }

    @ViewBuilder private func slot(_ side: Side) -> some SwiftUI.View {
        if device.side == side {
            screen(device.name, nil, "desktopcomputer", Theme.accent)
                .foregroundStyle(.white)
                .offset(offset)
                .zIndex(1)
                .gesture(DragGesture().onChanged { offset = $0.translation }.onEnded { drop(from: side, by: $0.translation) })
        } else {
            RoundedRectangle(cornerRadius: 12)
                .strokeBorder(Theme.muted, style: StrokeStyle(lineWidth: 1.5, dash: [5]))
                .frame(width: Self.cell.width, height: Self.cell.height)
                .contentShape(Rectangle())
                .onTapGesture { put(side) }
        }
    }

    private func screen(_ name: String, _ hint: String?, _ symbol: String, _ fill: Color) -> some SwiftUI.View {
        VStack(spacing: 3) {
            Image(systemName: symbol)
            Text(name).lineLimit(2).multilineTextAlignment(.center)
            if let hint { Text(hint).foregroundStyle(Theme.muted) }
        }
        .font(.footnote)
        .padding(6)
        .frame(width: Self.cell.width, height: Self.cell.height)
        .background(fill, in: RoundedRectangle(cornerRadius: 12))
        .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(Theme.line))
    }

    private func drop(from side: Side, by moved: CGSize) {
        let (width, height) = (Self.cell.width + Self.gap, Self.cell.height + Self.gap)
        let start: CGPoint = switch side {
        case .left: CGPoint(x: -width, y: 0)
        case .right: CGPoint(x: width, y: 0)
        default: CGPoint(x: 0, y: -height)
        }
        let end = CGPoint(x: start.x + moved.width, y: start.y + moved.height)
        offset = .zero
        if end.y < -height / 2, abs(end.x) < width / 2 { put(.top) } else if abs(end.x) >= width / 2 { put(end.x < 0 ? .left : .right) }
    }

    private func words(_ side: Side?) -> String {
        switch side {
        case .left: "trái"
        case .right: "phải"
        case .top: "trên"
        case .bottom: "dưới"
        case nil: "chưa đặt"
        }
    }
}
