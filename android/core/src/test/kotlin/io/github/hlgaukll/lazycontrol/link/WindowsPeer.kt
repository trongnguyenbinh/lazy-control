package io.github.hlgaukll.lazycontrol.link

import java.io.Closeable
import java.io.File
import java.nio.file.Files
import java.util.UUID
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread

class WindowsPeer private constructor(private val program: File) : Closeable {
    private val folder = Files.createTempDirectory("lazy-control-peer").toFile()
    private val keyName = "LazyControl.LinkPeer.${UUID.randomUUID()}"
    private val process = ProcessBuilder(program.path, "run", folder.path, keyName).redirectError(File(folder, "errors.txt")).start()
    private val input = process.outputStream.bufferedWriter()
    val lines = CopyOnWriteArrayList<String>()

    init {
        thread(isDaemon = true) { process.inputStream.bufferedReader().forEachLine { lines += it } }
    }

    fun say(line: String) {
        input.write(line + "\n")
        input.flush()
    }

    suspend fun expect(start: String, count: Int = 1): String {
        try {
            eventually(20_000) { lines.count { it.startsWith(start) } >= count }
        } catch (error: Exception) {
            throw AssertionError("'$start' did not come $count times. Lines: $lines ${File(folder, "errors.txt").readText()}", error)
        }
        return lines.filter { it.startsWith(start) }[count - 1]
    }

    override fun close() {
        input.close()
        if (!process.waitFor(10, TimeUnit.SECONDS)) process.destroyForcibly().waitFor()
        ProcessBuilder(program.path, "clean", folder.path, keyName).start().waitFor(10, TimeUnit.SECONDS)
        folder.deleteRecursively()
    }

    companion object {
        private val built = File(System.getenv("LINK_PEER") ?: System.getProperty("linkPeer"))

        val isBuilt: Boolean get() = built.isFile

        fun start() = WindowsPeer(built)
    }
}
