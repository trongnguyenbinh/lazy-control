import SwiftUI
import UIKit

final class DraftTextView: UITextView {
    var deletedNothing: () -> Void = {}
    var takesFocus = false
    private var run = DeleteRun()

    override func deleteBackward() {
        if run.reachesOtherSide(isEmpty: text.isEmpty, at: CACurrentMediaTime()) { deletedNothing() }
        super.deleteBackward()
    }

    override func didMoveToWindow() {
        super.didMoveToWindow()
        if window != nil, takesFocus { becomeFirstResponder() }
    }
}

struct DraftField: UIViewRepresentable {
    let text: String
    let lines: Int
    let label: String
    let takesFocus: Bool
    let typed: (String) -> String
    let deletedNothing: () -> Void
    let left: () -> Void

    static let hint = "Gõ xong bấm Gửi"
    static let inset = UIEdgeInsets(top: 11, left: 14, bottom: 11, right: 14)

    @MainActor final class Coordinator: NSObject, UITextViewDelegate {
        var field: DraftField

        init(field: DraftField) {
            self.field = field
        }

        func textViewDidChange(_ view: UITextView) {
            let wanted = field.typed(view.text)
            if view.text != wanted { view.text = wanted }
        }

        func textViewDidEndEditing(_ view: UITextView) {
            DispatchQueue.main.async { [left = field.left] in if view.window != nil { left() } }
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator(field: self) }

    func makeUIView(context: Context) -> DraftTextView {
        let view = DraftTextView()
        view.delegate = context.coordinator
        view.font = .preferredFont(forTextStyle: .body)
        view.adjustsFontForContentSizeCategory = true
        view.textColor = UIColor(Theme.text)
        view.backgroundColor = .clear
        view.textContainerInset = Self.inset
        view.textContainer.lineFragmentPadding = 0
        view.accessibilityHint = Self.hint
        view.takesFocus = takesFocus
        view.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        return view
    }

    func updateUIView(_ view: DraftTextView, context: Context) {
        context.coordinator.field = self
        view.deletedNothing = deletedNothing
        view.accessibilityLabel = label
        if view.text != text { view.text = text }
    }

    func sizeThatFits(_ proposal: ProposedViewSize, uiView view: DraftTextView, context: Context) -> CGSize? {
        guard let width = proposal.width, width.isFinite, width > 0 else { return nil }
        let line = view.font?.lineHeight ?? 20
        let most = line * CGFloat(lines) + Self.inset.top + Self.inset.bottom
        let needed = view.sizeThatFits(CGSize(width: width, height: .greatestFiniteMagnitude)).height
        return CGSize(width: width, height: max(min(needed, most).rounded(.up), Theme.touch))
    }
}

final class DirectTextView: UITextView {
    var label = ""

    override var editingInteractionConfiguration: UIEditingInteractionConfiguration { .none }
    override var accessibilityLabel: String? { get { label } set {} }
    override var accessibilityValue: String? { get { "" } set {} }
    override func accessibilityActivate() -> Bool { becomeFirstResponder() }

    override func didMoveToWindow() {
        super.didMoveToWindow()
        if window != nil, takesFocus { becomeFirstResponder() }
    }

    var takesFocus = false
}

struct DirectKeys: UIViewRepresentable {
    let label: String
    let takesFocus: Bool
    let caretMoves: Int
    let changed: (TypedChange) -> Void
    let left: () -> Void

    static let filler = String(repeating: "a ", count: 500) + "\n"
    static let fewest = 200

    @MainActor final class Coordinator: NSObject, UITextViewDelegate {
        var keys: DirectKeys
        private var known = DirectKeys.filler

        init(keys: DirectKeys) {
            self.keys = keys
        }

        func refill(_ view: UITextView) {
            known = DirectKeys.filler
            view.text = known
            view.selectedRange = NSRange(location: view.text.utf16.count, length: 0)
        }

        func textViewDidChange(_ view: UITextView) {
            let change = TypedChange(from: known, to: view.text)
            known = view.text
            guard change.deleted <= DirectKeys.fewest / 2 else { return refill(view) }
            keys.changed(change)
            if known.count < DirectKeys.fewest || change.inserted.contains(where: \.isWhitespace) { refill(view) }
        }

        func textViewDidChangeSelection(_ view: UITextView) {
            DispatchQueue.main.async {
                let end = NSRange(location: view.text.utf16.count, length: 0)
                if view.selectedRange != end { view.selectedRange = end }
            }
        }

        func textViewDidEndEditing(_ view: UITextView) {
            DispatchQueue.main.async { [left = keys.left] in if view.window != nil { left() } }
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator(keys: self) }

    func makeUIView(context: Context) -> DirectTextView {
        let view = DirectTextView()
        view.delegate = context.coordinator
        (view.textColor, view.tintColor, view.backgroundColor) = (.clear, .clear, .clear)
        view.isUserInteractionEnabled = false
        view.showsVerticalScrollIndicator = false
        view.autocorrectionType = .no
        view.spellCheckingType = .no
        view.autocapitalizationType = .none
        view.smartQuotesType = .no
        view.smartDashesType = .no
        view.smartInsertDeleteType = .no
        view.inlinePredictionType = .no
        view.accessibilityHint = "Mỗi phím gõ trên bàn phím được gửi đi ngay"
        view.takesFocus = takesFocus
        context.coordinator.refill(view)
        return view
    }

    func updateUIView(_ view: DirectTextView, context: Context) {
        let hasMoved = context.coordinator.keys.caretMoves != caretMoves
        context.coordinator.keys = self
        view.label = label
        if hasMoved { context.coordinator.refill(view) }
    }
}
