import CoreGraphics
import Foundation

func checkGestures() {
    let arrow: UInt64 = 0x840000
    func entry(_ isOn: Bool, _ numbers: [Int]? = nil) -> [String: Any] {
        numbers.map { ["enabled": isOn, "value": ["parameters": $0, "type": "standard"]] } ?? ["enabled": isOn]
    }
    let usual: [(Gesture, CGKeyCode)] = [(.spaceLeft, 123), (.spaceRight, 124), (.overview, 126), (.appWindows, 125)]
    for (gesture, code) in usual {
        expect(SystemShortcut.of(gesture, in: [:]) == SystemShortcut(code: code, flags: CGEventFlags(rawValue: arrow)), "\(gesture) has its usual key")
    }
    expect(SystemShortcut.of(.spaceLeft, in: ["79": entry(true)])?.code == 123, "an entry without keys keeps the usual one")
    let changed = SystemShortcut.of(.overview, in: ["32": entry(true, [65535, 96, 0x100000])])
    expect(changed == SystemShortcut(code: 96, flags: .maskCommand), "a changed shortcut is used")
    expect(SystemShortcut.of(.appWindows, in: ["33": entry(false, [65535, 125, Int(arrow)])]) == nil, "a shortcut that is off is not pressed")
    expect(SystemShortcut.of(.apps, in: [:]) == nil && SystemShortcut.app(for: .apps) != nil, "the list of apps is opened as an app")
    expect(SystemShortcut.of(.back, in: [:])?.code == 33 && SystemShortcut.of(.zoomIn, in: [:])?.flags == .maskCommand, "keys for apps")
    var scroll = SmoothScroll()
    scroll.add(vertical: 7, horizontal: -3)
    var (sum, times) = ((0, 0), 0)
    while let part = scroll.next() {
        sum = (sum.0 + Int(part.vertical), sum.1 + Int(part.horizontal))
        times += 1
    }
    expect(sum == (140, -60) && (6...40).contains(times), "a step is spread and arrives whole: \(sum) in \(times)")
    print("ok: gestures use the shortcuts of this Mac, scrolling is spread")
}
