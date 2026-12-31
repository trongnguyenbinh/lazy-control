package io.github.hlgaukll.lazycontrol

import android.content.Context
import android.content.pm.ApplicationInfo
import android.util.Log
import io.github.hlgaukll.lazycontrol.link.SilenceException

class LinkLog(context: Context) {
    private val isOn = context.applicationInfo.flags and ApplicationInfo.FLAG_DEBUGGABLE != 0

    fun failed(step: String, error: Throwable) {
        if (isOn) Log.w(TAG, lineOf(step, error))
    }

    companion object {
        private const val TAG = "LazyControlLink"
        private const val MAX_CAUSES = 8

        fun lineOf(step: String, error: Throwable): String =
            "$step: ${chainOf(error)}" + if (error is SilenceException) " ${error.milliseconds} ms" else ""

        fun chainOf(error: Throwable): String =
            generateSequence(error) { it.cause }.take(MAX_CAUSES).joinToString(" < ") { it.javaClass.name }
    }
}
