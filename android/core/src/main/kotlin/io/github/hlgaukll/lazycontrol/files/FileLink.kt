package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.refuse
import java.io.IOException
import java.nio.ByteBuffer
import java.util.concurrent.atomic.AtomicLong
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit
import kotlinx.coroutines.withContext

internal class WantedPiece(private val id: String, val file: ReceivedFile, val position: Long, val length: Int) {
    fun request(number: UInt) = ReadRequest(number, id, file.index, position, length)
}

internal class FileLink(private val channel: FilesChannel, private val answers: FileAnswers, private val timer: Timer) {
    private val requests = OpenRequests(timer, ::endSilence)
    private val piecesInMemory = Semaphore(OpenRequests.MAX_REQUESTS)
    private val broken = CompletableDeferred<IOException>()

    val number: Long = numbers.incrementAndGet()

    @Volatile
    var isSilent = false
        private set

    @Volatile
    var hasAnswered = false
        private set

    suspend fun run(): Unit = coroutineScope {
        launch { throw broken.await() }
        while (true) handle(receive())
    }

    fun breakOff(error: InvalidContentException) {
        broken.complete(error)
    }

    fun close() = requests.close()

    suspend fun list(id: String, from: Int, pause: PauseSwitch): ItemsPage {
        val answer = ask(0, pause) { Message(MessageType.LIST, ListRequest(it, id, from).write()) }
        return (answer as Answer.Items).page
    }

    suspend fun read(piece: WantedPiece, pause: PauseSwitch, use: suspend (ByteBuffer) -> Unit) = piecesInMemory.withPermit {
        val answer = ask(piece.length, pause) { Message(MessageType.READ, piece.request(it).write()) }
        use((answer as Answer.Content).content)
    }

    private fun endSilence() {
        isSilent = true
        broken.complete(IOException("The other side does not answer."))
    }

    private suspend fun receive(): Message = try {
        channel.receive()
    } catch (error: InvalidContentException) {
        requests.failLists(error)
        throw error
    }

    private suspend fun ask(length: Int, pause: PauseSwitch, build: (UInt) -> Message): Answer {
        val request = requests.open(length, pause)
        try {
            withContext(NonCancellable) { channel.send(build(request.number)) }
        } catch (_: IOException) {
            throw ConnectionLostException()
        }
        val answer = timer.within(ANSWER_LIMIT) { request.answer.await() }
        if (answer == null) {
            requests.narrow()
            throw NoAnswerException()
        }
        if (answer is Answer.Failed) throw ReadRefusedException(answer.reason)
        return answer
    }

    private fun CoroutineScope.handle(message: Message) {
        when (message.type) {
            MessageType.LIST -> answers.answer(this, ListRequest.read(message.content))
            MessageType.READ -> answers.answer(this, ReadRequest.read(message.content))
            MessageType.ITEMS -> ItemsPage.read(message.content).let { answered(it.request, Answer.Items(it)) }
            MessageType.BYTES -> Piece.read(message.content).let { answered(it.request, Answer.Content(it.data)) }
            MessageType.READ_FAILED -> ReadFailure.read(message.content).let { answered(it.request, Answer.Failed(it.reason)) }
            else -> refuse("${message.type} does not belong on the files connection.")
        }
    }

    private fun answered(number: UInt, answer: Answer) {
        hasAnswered = true
        requests.complete(number, answer)
    }

    private companion object {
        const val ANSWER_LIMIT = 30_000L
        val numbers = AtomicLong()
    }
}
