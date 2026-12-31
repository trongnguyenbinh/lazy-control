package io.github.hlgaukll.lazycontrol.link

import java.math.BigInteger
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.Signature
import java.security.cert.CertificateFactory
import java.security.cert.X509Certificate
import java.security.spec.ECGenParameterSpec
import java.time.Instant
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.time.temporal.ChronoUnit
import kotlin.random.Random

object TestIdentities {
    private const val SEQUENCE = 0x30
    private const val SET = 0x31
    private const val INTEGER = 0x02
    private const val BIT_STRING = 0x03
    private const val TEXT = 0x0c
    private const val TIME = 0x17
    private const val VERSION = 0xa0
    private val algorithm = "300a06082a8648ce3d040302".hexToByteArray()
    private val commonName = "0603550403".hexToByteArray()
    private val times = DateTimeFormatter.ofPattern("yyMMddHHmmss'Z'").withZone(ZoneOffset.UTC)
    private val pool = List(3) { create() }.sortedBy { it.id }

    val lower = pool[0]
    val higher = pool[1]
    val highest = pool[2]

    fun below(id: String): Identity = generateSequence { create() }.first { it.id < id }

    fun above(id: String): Identity = generateSequence { create() }.first { it.id > id }

    private fun create(): Identity {
        val keys = KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1")) }.generateKeyPair()
        val certificate = CertificateFactory.getInstance("X.509").generateCertificate(encoded(keys).inputStream()) as X509Certificate
        return Identity(certificate, keys.private)
    }

    private fun encoded(keys: KeyPair): ByteArray {
        val name = der(SEQUENCE, der(SET, der(SEQUENCE, commonName, der(TEXT, "Lazy Control".encodeToByteArray()))))
        val now = Instant.now()
        val validity = der(SEQUENCE, time(now.minus(1, ChronoUnit.DAYS)), time(now.plus(2, ChronoUnit.DAYS)))
        val version = der(VERSION, der(INTEGER, byteArrayOf(2)))
        val serial = der(INTEGER, BigInteger.valueOf(Random.nextLong(1, Long.MAX_VALUE)).toByteArray())
        val content = der(SEQUENCE, version, serial, algorithm, name, validity, name, keys.public.encoded)
        val signature = Signature.getInstance("SHA256withECDSA").apply {
            initSign(keys.private)
            update(content)
        }.sign()
        return der(SEQUENCE, content, algorithm, der(BIT_STRING, byteArrayOf(0), signature))
    }

    private fun time(instant: Instant) = der(TIME, times.format(instant).encodeToByteArray())

    private fun der(tag: Int, vararg parts: ByteArray): ByteArray {
        val size = parts.sumOf { it.size }
        val length = when {
            size < 0x80 -> byteArrayOf(size.toByte())
            size < 0x100 -> byteArrayOf(0x81.toByte(), size.toByte())
            else -> byteArrayOf(0x82.toByte(), (size shr 8).toByte(), size.toByte())
        }
        return parts.fold(byteArrayOf(tag.toByte()) + length) { all, part -> all + part }
    }
}
