package io.github.hlgaukll.lazycontrol.link

import java.security.MessageDigest
import java.security.cert.Certificate

object DeviceId {
    private const val LENGTH = 64

    fun isValid(id: String): Boolean = Hex.isLowerCase(id, LENGTH)

    fun of(certificate: Certificate): String = MessageDigest.getInstance("SHA-256").digest(certificate.encoded).toHexString()
}
