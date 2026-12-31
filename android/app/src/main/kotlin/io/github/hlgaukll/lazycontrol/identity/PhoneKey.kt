package io.github.hlgaukll.lazycontrol.identity

import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import java.math.BigInteger
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.SecureRandom
import java.security.spec.ECGenParameterSpec
import java.util.Date
import javax.security.auth.x500.X500Principal

class PhoneKey(private val alias: String = ALIAS) {
    @Synchronized
    fun entry(): KeyStore.PrivateKeyEntry {
        val store = KeyStore.getInstance(PROVIDER).apply { load(null) }
        return stored(store) ?: create(store)
    }

    private fun stored(store: KeyStore) = store.getEntry(alias, null) as? KeyStore.PrivateKeyEntry

    private fun create(store: KeyStore): KeyStore.PrivateKeyEntry {
        val wanted = KeyGenParameterSpec.Builder(alias, KeyProperties.PURPOSE_SIGN)
            .setAlgorithmParameterSpec(ECGenParameterSpec(CURVE))
            .setDigests(
                KeyProperties.DIGEST_NONE,
                KeyProperties.DIGEST_SHA256,
                KeyProperties.DIGEST_SHA384,
                KeyProperties.DIGEST_SHA512
            )
            .setCertificateSubject(X500Principal(SUBJECT))
            .setCertificateSerialNumber(BigInteger(SERIAL_BITS, SecureRandom()).setBit(0))
            .setCertificateNotBefore(Date(VALID_FROM))
            .setCertificateNotAfter(Date(VALID_TO))
            .build()
        KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, PROVIDER).apply { initialize(wanted) }.generateKeyPair()
        return checkNotNull(stored(store)) { "The key was not stored." }
    }

    private companion object {
        const val PROVIDER = "AndroidKeyStore"
        const val ALIAS = "lazy-control"
        const val CURVE = "secp256r1"
        const val SUBJECT = "CN=Lazy Control"
        const val SERIAL_BITS = 64
        const val VALID_FROM = 1_577_836_800_000
        const val VALID_TO = 2_461_449_600_000
    }
}
