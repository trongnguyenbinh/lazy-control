import Foundation
import Security

struct KeychainFault: Error {
    let status: OSStatus
}

struct IdentityStore {
    let service: String

    func identity() throws -> IdentityBytes {
        if let certificate = try read("certificate"), let key = try read("key") {
            return IdentityBytes(certificate: certificate, key: key)
        }
        let created = try createIdentity()
        try write(created.certificate, as: "certificate")
        try write(created.key, as: "key")
        return created
    }

    private func item(_ account: String) -> [CFString: Any] {
        [kSecClass: kSecClassGenericPassword, kSecAttrService: service, kSecAttrAccount: account]
    }

    private func read(_ account: String) throws -> Data? {
        var found: CFTypeRef?
        let status = SecItemCopyMatching(item(account).merging([kSecReturnData: true]) { $1 } as CFDictionary, &found)
        if status == errSecItemNotFound { return nil }
        guard status == errSecSuccess, let content = found as? Data else { throw KeychainFault(status: status) }
        return content
    }

    private func write(_ content: Data, as account: String) throws {
        let removed = SecItemDelete(item(account) as CFDictionary)
        guard removed == errSecSuccess || removed == errSecItemNotFound else { throw KeychainFault(status: removed) }
        let added = item(account).merging([
            kSecValueData: content,
            kSecAttrAccessible: kSecAttrAccessibleWhenUnlockedThisDeviceOnly,
        ]) { $1 }
        let status = SecItemAdd(added as CFDictionary, nil)
        guard status == errSecSuccess else { throw KeychainFault(status: status) }
    }
}
