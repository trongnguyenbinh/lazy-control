package io.github.hlgaukll.lazycontrol.files

import java.io.IOException
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.security.MessageDigest
import kotlinx.coroutines.CompletableDeferred

fun sha256(content: ByteArray): String = MessageDigest.getInstance("SHA-256").digest(content).toHexString()

fun contentOf(size: Int, seed: Int): ByteArray = ByteArray(size) { ((it * 31 + it / 257) xor seed).toByte() }

class MemorySource(override val name: String, override val count: Int, private val entries: List<SourceEntry>, contents: Map<Int, ByteArray>) :
    FileSource {
    private val contents = HashMap(contents)
    val stamps = HashMap<Int, FileStamp>()
    val unreadable = HashSet<Int>()

    @Volatile
    var isClosed = false
        private set

    override suspend fun list(): List<SourceEntry> = entries

    override suspend fun stampOf(entry: Int): FileStamp {
        if (entry in unreadable) throw IOException("No access.")
        return stamps[entry] ?: FileStamp(entries[entry].size!!, entries[entry].modified)
    }

    override suspend fun read(entry: Int, position: Long, target: ByteBuffer) {
        val content = contents.getValue(entry)
        target.put(content, position.toInt(), minOf(target.remaining(), content.size - position.toInt()))
    }

    override fun close() {
        isClosed = true
    }

    companion object {
        fun of(vararg files: Pair<String, ByteArray>) = MemorySource(
            files.first().first, files.size,
            files.map { SourceEntry(it.first, isFolder = false, size = it.second.size.toLong(), modified = 1_600_000_000_000) },
            files.withIndex().associate { it.index to it.value.second }
        )
    }
}

class MemoryFolder : ReceivingFolder {
    class Stored(val path: String, val size: Long, val modified: Long) {
        val content = ByteArray(size.toInt())
        var isFinished = false
        var isPublished = false
    }

    private val files = mutableListOf<Stored>()
    val folders = mutableListOf<String>()
    var free = Long.MAX_VALUE
    var fullWrites = 0
    var publishFailure: Exception? = null
    var refusesFolders = false
    var isBroken = false
    var failsToDelete = false
    var failsToForget = false
    var created: CompletableDeferred<Unit>? = null
    var publishing: CompletableDeferred<Unit>? = null
    val isStoredOrPublished = CompletableDeferred<Unit>()
    var forgotten = 0
    val taken = mutableSetOf<String>()
    override var maxNameBytes = 255

    @get:Synchronized
    val published: Map<String, String> get() = files.filter { it.isPublished }.associate { it.path to sha256(it.content) }

    @get:Synchronized
    val pending: List<String> get() = files.filter { !it.isPublished }.map { it.path }

    @Synchronized
    fun modifiedOf(path: String) = files.single { it.path == path }.modified

    override suspend fun freeSpace(): Long = free

    @Synchronized
    private fun has(name: String) = files.any { it.path.substringBefore('/') == name } || folders.any { it.substringBefore('/') == name }

    override suspend fun isTaken(name: String): Boolean = name in taken || has(name)

    override suspend fun deleteForgotten() {
        forgotten++
        check(!failsToForget)
    }

    override suspend fun createFolder(path: String) {
        if (refusesFolders) throw IOException("No empty folders.")
        folders += path
    }

    override suspend fun create(path: String, size: Long, modified: Long): PendingFile {
        check(!isBroken)
        val stored = Stored(path, size, modified)
        synchronized(this) {
            check(files.none { it.path == path })
            files += stored
        }
        created?.let {
            isStoredOrPublished.complete(Unit)
            it.await()
        }
        return MemoryFile(stored)
    }

    private inner class MemoryFile(private val stored: Stored) : PendingFile {
        override suspend fun write(position: Long, content: ByteBuffer) {
            synchronized(this@MemoryFolder) {
                check(!stored.isFinished)
                if (fullWrites > 0) {
                    fullWrites--
                    throw StorageFullException()
                }
                content.get(stored.content, position.toInt(), content.remaining())
            }
        }

        override suspend fun finish() {
            stored.isFinished = true
        }

        override suspend fun publish() {
            publishFailure?.let { throw it }
            synchronized(this@MemoryFolder) {
                check(stored.isFinished)
                stored.isPublished = true
            }
            publishing?.let {
                isStoredOrPublished.complete(Unit)
                it.await()
            }
        }

        override suspend fun delete() {
            check(!failsToDelete)
            synchronized(this@MemoryFolder) { files.remove(stored) }
        }
    }
}

private fun patternAt(position: Long) = position * 0x9E3779B97F4A7C1uL.toLong() + 7

fun fillPattern(position: Long, target: ByteBuffer) {
    target.order(ByteOrder.LITTLE_ENDIAN)
    var at = position
    while (target.remaining() >= 8) {
        target.putLong(patternAt(at))
        at += 8
    }
    while (target.hasRemaining()) target.put(patternAt(at++).toByte())
}

class GeneratedSource(private val size: Long) : FileSource {
    override val name = "big.bin"
    override val count = 1

    override suspend fun list() = listOf(SourceEntry("big.bin", isFolder = false, size = size, modified = 5))

    override suspend fun stampOf(entry: Int) = FileStamp(size, 5)

    override suspend fun read(entry: Int, position: Long, target: ByteBuffer) = fillPattern(position, target)

    override fun close() = Unit
}

class CheckingFolder : ReceivingFolder {
    private val expected = ByteBuffer.allocate(1_048_576)
    private val positions = HashSet<Long>()
    var bytes = 0L
        private set
    var wrongPieces = 0
        private set
    var isPublished = false
        private set
    override val maxNameBytes = 255

    override suspend fun freeSpace() = Long.MAX_VALUE

    override suspend fun isTaken(name: String) = false

    override suspend fun deleteForgotten() = Unit

    override suspend fun createFolder(path: String) = Unit

    override suspend fun create(path: String, size: Long, modified: Long) = object : PendingFile {
        override suspend fun write(position: Long, content: ByteBuffer) {
            expected.clear().limit(content.remaining())
            fillPattern(position, expected)
            expected.flip()
            bytes += content.remaining()
            if (!positions.add(position) || expected != content) wrongPieces++
        }

        override suspend fun finish() = Unit

        override suspend fun publish() {
            isPublished = true
        }

        override suspend fun delete() = Unit
    }
}
