import SwiftUI

struct HomePage: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        MissingBanner(model: model)
        TrustBanner(model: model)
        if model.snapshot.devices.isEmpty {
            start
        } else {
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 12) {
                    devices.frame(minWidth: 320, idealWidth: 320, maxWidth: .infinity)
                    input.frame(minWidth: 320, idealWidth: 320, maxWidth: .infinity)
                }
                .fixedSize(horizontal: false, vertical: true)
                VStack(spacing: 12) {
                    devices
                    input
                }
            }
        }
    }

    private var start: some SwiftUI.View {
        Card {
            CardTitle(symbol: "plus", text: t("home.start"))
            Text(t("home.startHint")).foregroundStyle(Theme.muted)
            ForEach(Array([t("home.step1"), t("home.step2"), t("home.step3")].enumerated()), id: \.offset) { number, step in
                HStack(alignment: .firstTextBaseline, spacing: 10) {
                    Text("\(number + 1)").font(.footnote.weight(.semibold)).foregroundStyle(Theme.accentText)
                        .frame(width: 24, height: 24).background(Theme.accentSoft, in: Circle())
                    Text(step)
                }
                .accessibilityElement(children: .combine)
            }
            Button(t("page.add")) { model.page = .pair }.buttonStyle(LazyButton(look: .primary))
        }
    }

    private var devices: some SwiftUI.View {
        Card(spacing: 4, fills: true) {
            HStack {
                CardTitle(symbol: "macbook.and.iphone", text: t("home.devices"))
                Button(t("home.all")) { model.page = .devices }.buttonStyle(.plain).foregroundStyle(Theme.accentText)
            }
            .padding(.bottom, 4)
            ForEach(Array(model.snapshot.devices.prefix(5).enumerated()), id: \.element.id) { number, device in
                if number > 0 { Divider() }
                HStack(spacing: 12) {
                    Image(systemName: Words.symbol(device.kind)).foregroundStyle(.white)
                        .frame(width: 40, height: 40)
                        .background(device.link == .connected ? Theme.accent : Theme.idle, in: Circle())
                        .accessibilityHidden(true)
                    RowLabel(title: device.name, hint: Texts.link(device))
                    Button { model.openRights(device.id) } label: { Image(systemName: "chevron.right") }
                        .buttonStyle(LazyButton()).accessibilityLabel(t("rights.of", device.name))
                }
                .padding(.vertical, 6)
            }
        }
    }

    private var input: some SwiftUI.View {
        Card(fills: true) {
            CardTitle(symbol: "computermouse", text: t("home.input"))
            Text(Words.control(model.snapshot))
            ForEach(model.computers.filter { $0.link == .connected }, id: \.id) { device in
                Divider()
                if device.permission == .denied {
                    Banner(tone: .plain, text: t("devices.denied", device.name, model.snapshot.name))
                } else if let side = device.side {
                    let words = Words.sides(side)
                    Text(t("devices.edges", words.there, model.snapshot.name, device.name, words.back)).fixedSize(horizontal: false, vertical: true)
                }
                Button(t("devices.place", device.name)) { model.page = .devices }.buttonStyle(LazyButton())
            }
        }
    }
}

struct CardTitle: SwiftUI.View {
    let symbol: String
    let text: String

    var body: some SwiftUI.View {
        HStack(spacing: 10) {
            Image(systemName: symbol).foregroundStyle(Theme.accentText).accessibilityHidden(true)
            Text(text).font(.headline).accessibilityAddTraits(.isHeader)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

struct MissingBanner: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        if model.system.missing > 0 {
            Banner(tone: .warning, text: t("system.missing", "\(model.system.missing)")) {
                Button(t("do.openSettings")) { model.page = .setup }.buttonStyle(LazyButton())
            }
        }
    }
}
