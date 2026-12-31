package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

internal class ConnectionLostException : Exception("The files connection has ended.")

internal class PausedException : Exception("The transfer is paused.")

internal class NoAnswerException : Exception("The other side did not answer in time.")

internal class ReadRefusedException(val reason: ReadFailureReason) : Exception("The other side answered $reason.")

internal sealed interface Answer {
    class Items(val page: ItemsPage) : Answer

    class Content(val content: ByteBuffer) : Answer

    class Failed(val reason: ReadFailureReason) : Answer
}

internal class OpenRequest(val number: UInt, private val length: Int) {
    val answer = CompletableDeferred<Answer>()
    val size: Int get() = length
    val isList: Boolean get() = length == 0

    fun fits(answer: Answer): Boolean = when (answer) {
        is Answer.Items -> isList
        is Answer.Content -> !isList && answer.content.remaining() == length
        is Answer.Failed -> true
    }
}

internal class OpenRequests(private val timer: Timer, private val silent: () -> Unit) {
    private val turn = Mutex()
    private val requests = HashMap<UInt, OpenRequest>()
    private val changes = MutableStateFlow(0L)
    private var openBytes = 0
    private var maxOpenBytes = MAX_BYTES
    private var lastNumber = 0u
    private var isClosed = false

    @Volatile
    var hasAnswered = false
        private set

    suspend fun open(length: Int, pause: PauseSwitch): OpenRequest = turn.withLock { awaitPlace(length, pause) }

    private suspend fun awaitPlace(length: Int, pause: PauseSwitch): OpenRequest {
        while (true) {
            val seen = changes.value
            if (pause.isPaused) throw PausedException()
            tryOpen(length)?.let { return it }
            timer.within(SILENCE_LIMIT) { changes.first { it != seen } } ?: breakOff()
        }
    }

    private fun breakOff(): Nothing {
        silent()
        close()
        throw ConnectionLostException()
    }

    @Synchronized
    fun narrow() {
        maxOpenBytes = maxOf(maxOpenBytes / 2, ReadRequest.MAX_LENGTH)
    }

    @Synchronized
    fun complete(number: UInt, answer: Answer) {
        val request = requests.remove(number) ?: refuse("The answer belongs to no open request.")
        openBytes -= request.size
        changes.update { it + 1 }
        if (request.fits(answer)) {
            hasAnswered = true
            request.answer.complete(answer)
        } else {
            val error = InvalidContentException("The answer does not fit its request.")
            request.answer.completeExceptionally(error)
            throw error
        }
    }

    @Synchronized
    fun failLists(error: InvalidContentException) {
        val lists = requests.filterValues { it.isList }
        requests -= lists.keys
        lists.values.forEach { it.answer.completeExceptionally(error) }
    }

    @Synchronized
    fun close() {
        isClosed = true
        requests.values.forEach { it.answer.completeExceptionally(ConnectionLostException()) }
        requests.clear()
        changes.update { it + 1 }
    }

    @Synchronized
    private fun tryOpen(length: Int): OpenRequest? {
        if (isClosed) throw ConnectionLostException()
        if (requests.size == MAX_REQUESTS || openBytes + length > maxOpenBytes) return null
        do lastNumber++ while (lastNumber in requests)
        openBytes += length
        return OpenRequest(lastNumber, length).also { requests[lastNumber] = it }
    }

    companion object {
        const val MAX_REQUESTS = 32
        const val MAX_BYTES = 8_388_608
        private const val SILENCE_LIMIT = 30_000L
    }
}
