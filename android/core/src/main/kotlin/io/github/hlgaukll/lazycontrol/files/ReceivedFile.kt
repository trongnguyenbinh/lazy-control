package io.github.hlgaukll.lazycontrol.files

import java.io.IOException
import java.nio.ByteBuffer
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext

internal class ReceivedFile(
    val index: Int,
    val item: FileItem,
    private val path: String,
    private val folder: ReceivingFolder,
    private val missing: (String) -> Unit,
    private val staysPending: () -> Boolean
) {
    private val turn = Mutex()
    private var file: PendingFile? = null
    private var left = item.size ?: 0

    @Volatile
    var isMissing = false
        private set

    suspend fun write(position: Long, content: ByteBuffer): Unit = turn.withLock {
        if (isMissing) return
        val length = content.remaining()
        val target = file ?: create()
        target.write(position, content)
        if (left == length.toLong()) target.finish()
        left -= length
        if (left == 0L && !staysPending()) publishNow()
    }

    suspend fun giveUp() = turn.withLock { giveUpNow() }

    suspend fun publish() = turn.withLock { if (!isMissing) publishNow() }

    suspend fun discard() = turn.withLock { deleteNow() }

    private suspend fun create(): PendingFile = withContext(NonCancellable) {
        folder.create(path, item.size ?: 0, item.modified).also { file = it }
    }

    private suspend fun publishNow(): Unit = withContext(NonCancellable) {
        val target = file ?: return@withContext
        try {
            target.publish()
            file = null
        } catch (_: IOException) {
            giveUpNow()
        } catch (_: RuntimeException) {
            giveUpNow()
        }
    }

    private suspend fun giveUpNow() {
        if (isMissing) return
        isMissing = true
        missing(item.path)
        deleteNow()
    }

    private suspend fun deleteNow(): Unit = withContext(NonCancellable) {
        val target = file ?: return@withContext
        file = null
        try {
            target.delete()
        } catch (_: IOException) {
            return@withContext
        } catch (_: RuntimeException) {
            return@withContext
        }
    }
}
