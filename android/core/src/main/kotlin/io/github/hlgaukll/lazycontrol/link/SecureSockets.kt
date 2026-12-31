package io.github.hlgaukll.lazycontrol.link

import java.net.Socket
import java.security.Principal
import java.security.PrivateKey
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.KeyManager
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLEngine
import javax.net.ssl.SSLException
import javax.net.ssl.SSLSocket
import javax.net.ssl.TrustManager
import javax.net.ssl.X509ExtendedKeyManager
import javax.net.ssl.X509ExtendedTrustManager

internal class SecureSockets(private val identity: Identity) {
    fun secure(raw: Socket, isClient: Boolean): SSLSocket {
        val context = SSLContext.getInstance("TLS")
        context.init(arrayOf<KeyManager>(OwnKey(identity)), arrayOf<TrustManager>(AnyCertificate), null)
        val socket = context.socketFactory.createSocket(raw, raw.inetAddress.hostAddress, raw.port, true) as SSLSocket
        socket.useClientMode = isClient
        if (!isClient) socket.needClientAuth = true
        socket.enabledProtocols = protocolsOf(socket.supportedProtocols)
        socket.startHandshake()
        return socket
    }

    private class OwnKey(private val identity: Identity) : X509ExtendedKeyManager() {
        override fun getClientAliases(keyType: String?, issuers: Array<out Principal>?) = aliases(keyType)

        override fun getServerAliases(keyType: String?, issuers: Array<out Principal>?) = aliases(keyType)

        override fun chooseClientAlias(keyTypes: Array<out String>?, issuers: Array<out Principal>?, socket: Socket?) =
            keyTypes?.firstNotNullOfOrNull(::alias)

        override fun chooseServerAlias(keyType: String?, issuers: Array<out Principal>?, socket: Socket?) = alias(keyType)

        override fun chooseEngineClientAlias(keyTypes: Array<out String>?, issuers: Array<out Principal>?, engine: SSLEngine?) =
            keyTypes?.firstNotNullOfOrNull(::alias)

        override fun chooseEngineServerAlias(keyType: String?, issuers: Array<out Principal>?, engine: SSLEngine?) = alias(keyType)

        override fun getCertificateChain(alias: String?): Array<X509Certificate>? =
            if (alias == ALIAS) arrayOf(identity.certificate) else null

        override fun getPrivateKey(alias: String?): PrivateKey? = if (alias == ALIAS) identity.privateKey else null

        private fun aliases(keyType: String?) = alias(keyType)?.let { arrayOf(it) }

        private fun alias(keyType: String?) = if (keyType?.startsWith(KEY_TYPE) == true) ALIAS else null
    }

    private object AnyCertificate : X509ExtendedTrustManager() {
        override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = requireOne(chain)

        override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?, socket: Socket?) = requireOne(chain)

        override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?, engine: SSLEngine?) = requireOne(chain)

        override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) = requireOne(chain)

        override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?, socket: Socket?) = requireOne(chain)

        override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?, engine: SSLEngine?) = requireOne(chain)

        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()

        private fun requireOne(chain: Array<out X509Certificate>?) {
            if (chain.isNullOrEmpty()) throw CertificateException("The other side shows no certificate.")
        }
    }

    companion object {
        private const val ALIAS = "lazy-control"
        private const val KEY_TYPE = "EC"
        private val PROTOCOLS = listOf("TLSv1.3", "TLSv1.2")

        fun protocolsOf(supported: Array<String>): Array<String> =
            PROTOCOLS.filter { it in supported }.ifEmpty { throw SSLException("This device has neither TLS 1.3 nor TLS 1.2.") }.toTypedArray()
    }
}
