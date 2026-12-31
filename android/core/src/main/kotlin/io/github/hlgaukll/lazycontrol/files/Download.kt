package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import java.io.IOException
import java.nio.ByteBuffer
import java.util.concurrent.atomic.AtomicLong
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch

internal class TransferEnd(val state: TransferState, val problem: TransferProblem? = null)

internal class SilentPcException : Exception("The other side answers nothing.")

internal class Download(
    private val id: String,
    private val link: StateFlow<FileLink?>,
    private val folder: ReceivingFolder,
    private val chosenNames: FreeNames,
    private val pause: PauseSwitch,
    private val mayPublish: () -> Boolean,
    private val progressed: () -> Unit,
    private val storageFull: () -> Unit
) {
    private val done = AtomicLong()
    private val silence = Silence()
    private val missingPaths = mutableListOf<String>()

    val doneBytes: Long get() = done.get()

    @Volatile
    var totalBytes = 0L
        private set

    val missing: List<String> get() = synchronized(missingPaths) { missingPaths.toList() }

    suspend fun run(): TransferEnd = try {
        receive()
    } catch (_: InvalidContentException) {
        failed(TransferProblem.RulesBroken)
    } catch (_: ReadRefusedException) {
        failed(TransferProblem.Gone)
    } catch (_: SilentPcException) {
        failed(TransferProblem.NoAnswer)
    } catch (_: NoAnswerException) {
        failed(TransferProblem.NoAnswer)
    } catch (_: IOException) {
        failed(TransferProblem.StorageUnavailable)
    } catch (error: CancellationException) {
        throw error
    } catch (_: RuntimeException) {
        failed(TransferProblem.StorageUnavailable)
    }

    private suspend fun receive(): TransferEnd {
        val list = readList()
        totalBytes = list.totalSize
        progressed()
        if (list.items.isEmpty()) return failed(TransferProblem.FilesMissing)
        val missingSpace = list.totalSize - folder.freeSpace()
        if (missingSpace > 0) return failed(TransferProblem.NoSpace(missingSpace))
        val tree = ReceivedTree(list, folder, chosenNames, ::addMissing)
        try {
            fetchAll(list, tree)
            if (!mayPublish()) throw CancellationException("The transfer has ended.")
            return if (tree.publish()) TransferEnd(TransferState.DONE) else failed(TransferProblem.FilesMissing)
        } finally {
            tree.discard()
        }
    }

    private suspend fun readList(): FileList {
        val list = FileList()
        do {
            val hasMore = ask { link ->
                val page = link.list(id, list.items.size, pause)
                if (!page.items.all(list::add)) {
                    throw InvalidContentException("The list is not allowed.").also(link::breakOff)
                }
                page.more
            }
        } while (hasMore)
        return list
    }

    private suspend fun fetchAll(list: FileList, tree: ReceivedTree) = coroutineScope {
        val wanted = Channel<WantedPiece>()
        repeat(OpenRequests.MAX_REQUESTS) {
            launch { for (piece in wanted) fetch(piece) }
        }
        for (index in list.items.indices) {
            val file = tree.add(index) ?: continue
            val size = file.item.size ?: 0
            var position = 0L
            do {
                val length = minOf(size - position, ReadRequest.MAX_LENGTH.toLong()).toInt()
                wanted.send(WantedPiece(id, file, position, length))
                position += length
            } while (position < size && !file.isMissing)
        }
        wanted.close()
    }

    private suspend fun fetch(piece: WantedPiece) {
        val file = piece.file
        while (!file.isMissing) {
            pause.awaitRunning()
            try {
                if (piece.length == 0) {
                    file.write(0, ByteBuffer.allocate(0))
                } else {
                    ask { it.read(piece, pause) { content -> file.write(piece.position, content) } }
                }
                done.addAndGet(piece.length.toLong())
                progressed()
                return
            } catch (_: StorageFullException) {
                storageFull()
            } catch (error: ReadRefusedException) {
                if (error.reason == ReadFailureReason.GONE) throw error
                file.giveUp()
            } catch (_: NoAnswerException) {
                file.giveUp()
            }
        }
    }

    private suspend fun <T> ask(question: suspend (FileLink) -> T): T {
        var withoutAnswer = 0
        var lost: FileLink? = null
        while (true) {
            pause.awaitRunning()
            val current = link.filterNotNull().first { it !== lost }
            try {
                return question(current).also { silence.end(current.number) }
            } catch (_: PausedException) {
                continue
            } catch (_: ConnectionLostException) {
                lost = current
                if (current.hasAnswered) silence.end(current.number)
                if (current.isSilent) silence.note(current.number)
            } catch (error: ReadRefusedException) {
                silence.end(current.number)
                throw error
            } catch (error: NoAnswerException) {
                withoutAnswer++
                if (withoutAnswer == MAX_ATTEMPTS) throw error
            }
        }
    }

    private fun addMissing(path: String) {
        synchronized(missingPaths) { missingPaths += path }
    }

    private fun failed(problem: TransferProblem) = TransferEnd(TransferState.FAILED, problem)

    private companion object {
        const val MAX_ATTEMPTS = 3
    }
}
