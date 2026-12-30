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
            Text("Giữ 7 ngày trên máy này. Không ghi phím, chữ, clipboard, tên app, tên máy hay địa chỉ. App không tự gửi đi đâu.")
                .font(.footnote).foregroundStyle(Theme.muted)
            Toggle("Chỉ hiện lỗi", isOn: $onlyFaults).tint(Theme.accent)
            Button(isShowingText ? "Ẩn nội dung sẽ xuất" : "Xem nội dung sẽ xuất") { isShowingText.toggle() }.buttonStyle(LazyButton())
            if isShowingText {
                ScrollView { Text(text.isEmpty ? "Chưa có gì" : text).font(.caption.monospaced()).frame(maxWidth: .infinity, alignment: .leading).textSelection(.enabled) }
                    .frame(maxHeight: 200)
            }
            ShareLink(item: JournalFile(name: fileName, text: text), preview: SharePreview(fileName)) { Label("Xuất file", systemImage: "square.and.arrow.up") }
                .buttonStyle(LazyButton(look: .primary)).disabled(text.isEmpty)
        }
        if shown.isEmpty {
            Card { Text(onlyFaults ? "Chưa có lỗi nào." : "Chưa có gì.") }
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
                .accessibilityLabel(line.isFault ? "Lỗi" : "")
            VStack(alignment: .leading, spacing: 1) {
                Text(line.text)
                Text(Date(timeIntervalSince1970: line.at), format: .dateTime.day().month().hour().minute().second())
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
