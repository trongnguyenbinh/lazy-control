package io.github.hlgaukll.lazycontrol.touchtest

import android.net.LocalServerSocket
import android.net.LocalSocket
import android.system.ErrnoException
import android.system.Os
import android.system.OsConstants
import java.io.IOException
import kotlin.concurrent.thread

class TouchTestSocket(private val answers: TouchAnswers) {
    private var listener: LocalServerSocket? = null

    @Volatile
    private var current: LocalSocket? = null

    fun open() {
        val opened = try {
            LocalServerSocket(NAME)
        } catch (_: IOException) {
            return
        }
        listener = opened
        thread(name = NAME, isDaemon = true) { accept(opened) }
    }

    fun close() {
        listener?.let { quietly { Os.shutdown(it.fileDescriptor, OsConstants.SHUT_RDWR) } }
        listener?.let { quietly(it::close) }
        listener = null
        current?.let { quietly(it::shutdownInput) }
    }

    private fun accept(listener: LocalServerSocket) {
        while (true) {
            val socket = try {
                listener.accept()
            } catch (_: IOException) {
                return
            }
            current = socket
            socket.use { answers.serve(it.inputStream, it.outputStream) }
            current = null
        }
    }

    private fun quietly(action: () -> Unit) {
        try {
            action()
        } catch (_: IOException) {
            return
        } catch (_: ErrnoException) {
            return
        }
    }

    private companion object {
        const val NAME = "lazycontrol.touchtest"
    }
}
