package io.github.hlgaukll.lazycontrol.link

import java.security.PrivateKey
import java.security.cert.X509Certificate

class Identity(val certificate: X509Certificate, internal val privateKey: PrivateKey) {
    val id: String = DeviceId.of(certificate)
}
