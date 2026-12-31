package io.github.hlgaukll.lazycontrol.ring

import android.content.Context
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.manage.RingPlayer
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

internal class Ringer(
    private val scope: CoroutineScope,
    context: Context,
    private val isServiceRunning: () -> StateFlow<Boolean>,
    private val phone: () -> ManagedPhone
) : RingPlayer {
    private val sound = RingSound(context)
    private val notice = RingNotice(context)
    private var ringing: Job? = null

    override fun start(number: Long) {
        scope.launch(Dispatchers.Main) {
            ringing?.cancel()
            ringing = scope.launch { ring(number) }
        }
    }

    override fun stop() {
        scope.launch(Dispatchers.Main) {
            ringing?.cancel()
            ringing = null
            silence()
        }
    }

    fun languageChanged() = notice.languageChanged()

    private suspend fun ring(number: Long) {
        val isRunning = withTimeoutOrNull(SERVICE_LIMIT) { isServiceRunning().first { it } } != null
        val isHeard = isRunning && begin()
        phone().answered(number, isHeard)
        while (isHeard) {
            delay(CHECK_INTERVAL)
            if (!sound.isPossible) phone().stopRinging()
        }
    }

    private fun begin(): Boolean {
        if (!sound.isPossible) return false
        return try {
            sound.start()
            phone().ringing.value?.let { notice.show(it.pcName) }
            true
        } catch (_: RuntimeException) {
            silence()
            false
        }
    }

    private fun silence() {
        sound.stop()
        notice.hide()
    }

    private companion object {
        const val SERVICE_LIMIT = 2_000L
        const val CHECK_INTERVAL = 500L
    }
}
