import Foundation
import MetricKit

final class CrashReports: NSObject, MXMetricManagerSubscriber {
    private let tell: @Sendable (String) -> Void

    init(tell: @escaping @Sendable (String) -> Void) {
        self.tell = tell
        super.init()
        MXMetricManager.shared.add(self)
    }

    func didReceive(_ payloads: [MXDiagnosticPayload]) {
        for crash in payloads.flatMap({ $0.crashDiagnostics ?? [] }) {
            let numbers = [crash.exceptionType, crash.exceptionCode, crash.signal].map { $0?.stringValue ?? "-" }.joined(separator: "/")
            tell("iOS report \(numbers), app \(crash.applicationVersion)")
        }
        for hang in payloads.flatMap({ $0.hangDiagnostics ?? [] }) {
            tell("iOS hang \(Int(hang.hangDuration.converted(to: .milliseconds).value)) ms, app \(hang.applicationVersion)")
        }
    }
}
