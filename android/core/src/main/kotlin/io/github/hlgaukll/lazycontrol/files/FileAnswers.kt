package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.refuse
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit

internal class FileAnswers(
    private val channel: FilesChannel,
    private val find: (String) -> OutgoingFiles?,
    private val answeredGone: (String) -> Unit,
    private val rulesBroken: (OutgoingFiles) -> Unit,
    private val progressed: () -> Unit
) {
    private val turns = Semaphore(MAX_ANSWERS_IN_MEMORY)
    private var openRequests = 0
    private var openBytes = 0

    fun answer(scope: CoroutineScope, request: ListRequest) = answer(scope, 0) { list(request) }

    fun answer(scope: CoroutineScope, request: ReadRequest) = answer(scope, request.length) { read(request) }

    private fun answer(scope: CoroutineScope, length: Int, build: suspend () -> Message) {
        open(length)
        scope.launch {
            turns.withPermit {
                val message = build()
                close(length)
                channel.send(message)
            }
        }
    }

    private fun list(request: ListRequest): Message {
        val files = find(request.id)?.files ?: return gone(request.request, request.id)
        return Message(MessageType.ITEMS, files.pageOf(request).write())
    }

    private suspend fun read(request: ReadRequest): Message {
        val offer = find(request.id)
        val files = offer?.files ?: return gone(request.request, request.id)
        try {
            files.check(request)
        } catch (error: InvalidContentException) {
            rulesBroken(offer)
            throw error
        }
        val result = files.read(request)
        if (offer.files == null) return gone(request.request, request.id)
        return when (result) {
            is ReadResult.Failed -> failed(request.request, result.reason)
            is ReadResult.Content -> {
                offer.served(request.length)
                progressed()
                Message(MessageType.BYTES, Piece(request.request, result.content).write())
            }
        }
    }

    private fun gone(request: UInt, id: String): Message {
        answeredGone(id)
        return failed(request, ReadFailureReason.GONE)
    }

    private fun failed(request: UInt, reason: ReadFailureReason) = Message(MessageType.READ_FAILED, ReadFailure(request, reason).write())

    @Synchronized
    private fun open(length: Int) {
        if (openRequests == OpenRequests.MAX_REQUESTS || openBytes + length > OpenRequests.MAX_BYTES) refuse("Too many requests are open.")
        openRequests++
        openBytes += length
    }

    @Synchronized
    private fun close(length: Int) {
        openRequests--
        openBytes -= length
    }

    private companion object {
        const val MAX_ANSWERS_IN_MEMORY = 4
    }
}
