package io.github.hlgaukll.lazycontrol.touchtest

import java.io.IOException
import java.io.InputStream
import java.io.OutputStream

class TouchAnswers {
    private var program: OutputStream? = null

    fun serve(input: InputStream, output: OutputStream) {
        synchronized(this) { program = output }
        try {
            while (true) {
                val question = input.read()
                if (question < 0) return
                write(output, question)
            }
        } catch (_: IOException) {
            return
        } finally {
            synchronized(this) { if (program === output) program = null }
        }
    }

    @Synchronized
    fun tell(signal: TouchSignal) {
        val output = program ?: return
        try {
            write(output, signal.number)
        } catch (_: IOException) {
            program = null
        }
    }

    @Synchronized
    private fun write(output: OutputStream, number: Int) {
        output.write(number)
        output.flush()
    }
}
