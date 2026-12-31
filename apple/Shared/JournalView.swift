import SwiftUI

struct JournalView: SwiftUI.View {
    let lines: [JournalLine]
    let text: String
    let fileName: String
    @State private var onlyFaults = false
    @State private var isShowingText = false

    var body: some SwiftUI.View {
        let shown = onlyFaults ? lines.filter(\.isFault) : lines
        Card {
            Text(t("journal.about"))
                .font(.footnote).foregroundStyle(Theme.muted)
            Toggle(t("journal.onlyFaults"), isOn: $onlyFaults).tint(Theme.accent)
            Button(isShowingText ? t("journal.hide") : t("journal.show")) { isShowingText.toggle() }.buttonStyle(LazyButton())
            if isShowingText {
                ScrollView { Text(text.isEmpty ? t("journal.empty") : text).font(.caption.monospaced()).frame(maxWidth: .infinity, alignment: .leading).textSelection(.enabled) }
                    .frame(maxHeight: 200)
            }
            ShareLink(item: JournalFile(name: fileName, text: text), preview: SharePreview(fileName)) { Label(t("journal.export"), systemImage: "square.and.arrow.up") }
                .buttonStyle(LazyButton(look: .primary)).disabled(text.isEmpty)
        }
        if shown.isEmpty {
            Card { Text(onlyFaults ? t("journal.noFaults") : t("journal.empty")) }
        } else {
            Card(spacing: 0) {
                LazyVStack(alignment: .leading, spacing: 0) {
                    ForEach(Array(shown.enumerated()), id: \.offset) { place, line in
                        if place > 0 { Divider() }
                        row(line)
                    }
                }
            }
        }
    }

    private func row(_ line: JournalLine) -> some SwiftUI.View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Image(systemName: line.isFault ? "exclamationmark.triangle" : "circle.fill")
                .imageScale(line.isFault ? .medium : .small)
                .scaleEffect(line.isFault ? 1 : 0.5)
                .foregroundStyle(line.isFault ? Theme.warning : Theme.muted)
                .frame(width: 20)
                .accessibilityLabel(line.isFault ? t("journal.fault") : "")
            VStack(alignment: .leading, spacing: 1) {
                Text(line.text)
                Text(Date(timeIntervalSince1970: line.at).formatted(.dateTime.day().month().hour().minute().second().locale(Speech.shared.locale)))
                    .font(.footnote).foregroundStyle(Theme.muted)
            }
        }
        .padding(.vertical, 8)
        .accessibilityElement(children: .combine)
    }
}

struct JournalFile: Transferable {
    let name: String
    let text: String

    static var transferRepresentation: some TransferRepresentation {
        FileRepresentation(exportedContentType: .json) { file in
            let place = FileManager.default.temporaryDirectory.appending(path: file.name)
            try Data(file.text.utf8).write(to: place, options: .atomic)
            return SentTransferredFile(place)
        }
    }
}
