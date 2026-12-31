package io.github.hlgaukll.lazycontrol.link

import java.nio.ByteBuffer
import java.security.MessageDigest
import java.security.SecureRandom

class PairingExchange(private val ownId: String, private val peerId: String, private val number: ByteArray = randomNumber()) {
    private enum class Step { NEW, AWAITS_HASH, AWAITS_NUMBER, AWAITS_CONFIRM, CONFIRMED_BY_PEER, FAILED }

    private val hash = sha256(number)
    private var peerHash: ByteArray? = null
    private var step = Step.NEW
    private var isConfirmed = false

    init {
        require(DeviceId.isValid(ownId) && DeviceId.isValid(peerId) && number.size == NUMBER_SIZE) { "The values for pairing are not valid." }
        if (ownId == peerId) refuse("A device cannot pair with itself.")
    }

    var digits: String? = null
        private set

    val hasPeerHash: Boolean get() = peerHash != null

    val isComplete: Boolean get() = isConfirmed && step == Step.CONFIRMED_BY_PEER

    fun start(): Message {
        check(step == Step.NEW) { "Pairing has started already." }
        step = Step.AWAITS_HASH
        return Message(MessageType.PAIR_HASH, hash)
    }

    fun receive(message: Message): Message? {
        check(step != Step.NEW) { "The own hash was not sent yet." }
        val current = step
        step = Step.FAILED
        return when {
            current == Step.AWAITS_HASH && message.type == MessageType.PAIR_HASH -> takeHash(message.content)
            current == Step.AWAITS_NUMBER && message.type == MessageType.PAIR_NUMBER -> takeNumber(message.content)
            current == Step.AWAITS_CONFIRM && message.type == MessageType.PAIR_CONFIRM -> takeConfirm()
            else -> refuse("${message.type} came out of order.")
        }
    }

    fun confirm(): Message {
        check(digits != null && step != Step.FAILED && !isConfirmed) { "There is nothing to confirm." }
        isConfirmed = true
        return Message(MessageType.PAIR_CONFIRM)
    }

    private fun takeHash(content: ByteArray): Message {
        peerHash = content
        if (content.contentEquals(hash)) refuse("The other side repeats the hash.")
        step = Step.AWAITS_NUMBER
        return Message(MessageType.PAIR_NUMBER, number)
    }

    private fun takeNumber(content: ByteArray): Message? {
        if (!sha256(content).contentEquals(peerHash)) refuse("The number does not match its hash.")
        digits = digitsFor(content)
        step = Step.AWAITS_CONFIRM
        return null
    }

    private fun takeConfirm(): Message? {
        step = Step.CONFIRMED_BY_PEER
        return null
    }

    private fun digitsFor(peerNumber: ByteArray): String {
        val ordered = listOf(ownId to number, peerId to peerNumber).sortedBy { it.first }
        val input = ordered.map { it.first.hexToByteArray() } + ordered.map { it.second }
        val start = ByteBuffer.wrap(sha256(*input.toTypedArray())).getInt().toUInt()
        return (start % DIGIT_LIMIT).toString().padStart(DIGIT_COUNT, '0')
    }

    private companion object {
        const val NUMBER_SIZE = 32
        const val DIGIT_COUNT = 6
        const val DIGIT_LIMIT = 1_000_000u

        fun randomNumber() = ByteArray(NUMBER_SIZE).also(SecureRandom()::nextBytes)

        fun sha256(vararg parts: ByteArray): ByteArray =
            MessageDigest.getInstance("SHA-256").apply { parts.forEach(::update) }.digest()
    }
}
