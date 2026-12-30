import CoreBluetooth
import Foundation

final class Trial: NSObject, CBPeripheralManagerDelegate {
    private let output: FileHandle
    private var manager: CBPeripheralManager?
    private var waiting = [
        ("own service, must work", CBUUID(string: "74D4D137-D5FD-4787-8D65-A478D3AF63F8")),
        ("HID 1812", CBUUID(string: "1812")),
        ("HID in 128 bits", CBUUID(string: "00001812-0000-1000-8000-00805F9B34FB")),
    ]

    init(output: FileHandle) {
        self.output = output
        super.init()
        manager = CBPeripheralManager(delegate: self, queue: .main)
    }

    private func tell(_ line: String) {
        output.write(Data((line + "\n").utf8))
    }

    func peripheralManagerDidUpdateState(_ manager: CBPeripheralManager) {
        tell("state \(manager.state.rawValue), authorization \(CBManager.authorization.rawValue)")
        switch manager.state {
        case .poweredOn: next()
        case .unknown, .resetting: break
        default: exit(1)
        }
    }

    private func next() {
        guard let (_, uuid) = waiting.first else {
            tell("done")
            exit(0)
        }
        let service = CBMutableService(type: uuid, primary: true)
        service.characteristics = [
            CBMutableCharacteristic(type: CBUUID(string: "2A4B"), properties: .read, value: nil, permissions: .readEncryptionRequired)
        ]
        manager?.add(service)
    }

    func peripheralManager(_ manager: CBPeripheralManager, didAdd service: CBService, error: Error?) {
        let (name, _) = waiting.removeFirst()
        let answer = (error as NSError?).map { "refused, \($0.domain) \($0.code): \($0.localizedDescription)" } ?? "accepted"
        tell("\(name): \(answer)")
        next()
    }
}

let path = CommandLine.arguments.dropFirst().first ?? NSTemporaryDirectory() + "mac-bluetooth.txt"
FileManager.default.createFile(atPath: path, contents: nil)
let trial = Trial(output: FileHandle(forWritingAtPath: path)!)
DispatchQueue.main.asyncAfter(deadline: .now() + 60) { exit(2) }
withExtendedLifetime(trial) { RunLoop.main.run() }
