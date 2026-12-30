import AppKit

let isBlocking = CommandLine.arguments.contains("block")
let seconds = 20.0
let keys: Set<UInt32> = [10, 11, 12]
let ordinary: Set<UInt32> = [1, 2, 3, 4, 5, 6, 7, 22, 25, 26, 27]

final class Seen {
    var counts: [UInt32: Int] = [:]
    var most: [UInt32: Int] = [:]
    var paths: [Int: (from: NSPoint, to: NSPoint)] = [:]
    var port: CFMachPort?

    func note(_ type: UInt32, _ event: CGEvent) {
        counts[type, default: 0] += 1
        guard let seen = NSEvent(cgEvent: event), seen.type == .gesture else { return }
        let touches = seen.allTouches()
        most[type] = max(most[type] ?? 0, touches.count)
        guard touches.count >= 3 else { return }
        for touch in touches {
            let id = touch.identity.hash
            paths[id] = (paths[id]?.from ?? touch.normalizedPosition, touch.normalizedPosition)
        }
    }
}

let seen = Seen()
seen.port = CGEvent.tapCreate(
    tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap, eventsOfInterest: ~CGEventMask(0),
    callback: { _, type, event, info in
        let seen = Unmanaged<Seen>.fromOpaque(info!).takeUnretainedValue()
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            CGEvent.tapEnable(tap: seen.port!, enable: true)
            return Unmanaged.passUnretained(event)
        }
        if keys.contains(type.rawValue) || ordinary.contains(type.rawValue) { return Unmanaged.passUnretained(event) }
        seen.note(type.rawValue, event)
        return isBlocking && (29...31).contains(type.rawValue) ? nil : Unmanaged.passUnretained(event)
    },
    userInfo: Unmanaged.passUnretained(seen).toOpaque())
guard let port = seen.port else {
    print("macOS chưa cho chương trình này bắt cử chỉ. Cần quyền Trợ năng cho Terminal.")
    exit(1)
}
CFRunLoopAddSource(CFRunLoopGetCurrent(), CFMachPortCreateRunLoopSource(nil, port, 0), .commonModes)
print(isBlocking ? "ĐANG CHẶN 20 giây. Vuốt 3 ngón trái, phải, lên, xuống." : "CHỈ XEM 20 giây. Vuốt 3 ngón trái, phải, lên, xuống.")
CFRunLoopRunInMode(.defaultMode, seconds, false)
CGEvent.tapEnable(tap: port, enable: false)
print("Loại sự kiện và số lần, không tính phím và chuột:", seen.counts.sorted { $0.key < $1.key }.map { "\($0.key): \($0.value)" }.joined(separator: ", "))
print("Nhiều ngón nhất đọc được theo loại:", seen.most.sorted { $0.key < $1.key }.map { "\($0.key): \($0.value)" }.joined(separator: ", "))
print("Số đường đi của ngón đọc được khi có từ 3 ngón:", seen.paths.count)
print("Mac có đổi màn hình hay mở Mission Control không: người thử ghi lại.")
