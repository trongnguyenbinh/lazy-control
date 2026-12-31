package io.github.hlgaukll.lazycontrol.background

import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.IBinder
import android.os.SystemClock
import io.github.hlgaukll.lazycontrol.LazyControlApplication
import io.github.hlgaukll.lazycontrol.connection.TransferItem
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch

class LinkService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val meter = SpeedMeter()
    private val parts by lazy { (application as LazyControlApplication).parts }
    private val notice by lazy { TransferNotice(this) }
    private var lastStart = 0
    private var isWatching = false
    private var isAllowRefused = false

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        lastStart = startId
        if (intent?.action == STOP_CONTROL) parts.remote.stop()
        if (intent?.action == STOP_RING) parts.phone.stopRinging()
        if (intent?.action == STOP_LOOK) intent.identifier?.let(parts.photos::stop)
        if (intent?.action == LOOK_SWIPED) intent.identifier?.let(parts.lookNotice::swiped)
        if (!comeForward()) {
            stopSelf(startId)
            return START_NOT_STICKY
        }
        parts.upkeep.serviceRuns(true)
        act(intent?.action)
        if (!isWatching) watch()
        return if (parts.settings.choices.value.isStayingConnected) START_STICKY else START_NOT_STICKY
    }

    override fun onDestroy() {
        scope.cancel()
        parts.upkeep.serviceRuns(false)
    }

    private fun comeForward(): Boolean = try {
        notice.prepareChannel()
        startForeground(TransferNotice.ID, notice.build(stateNow(parts.desk.view.value.transfers)), ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE)
        true
    } catch (_: IllegalStateException) {
        false
    } catch (_: SecurityException) {
        false
    }

    private fun act(action: String?) {
        if (parts.remote.view.value.controller != null) return
        if (action == ALLOW_CONTROL) allowControl()
        val open = parts.desk.view.value.transfers.filter { !it.isEnded }
        when (action) {
            PAUSE -> open.filter { it.canPause }.forEach { parts.desk.pause(it.number) }
            RESUME -> open.filter { it.canResume }.forEach { parts.desk.resume(it.number) }
            CANCEL -> open.forEach { parts.desk.cancel(it.number) }
        }
    }

    private fun allowControl() {
        isAllowRefused = !parts.remote.allowAgain()
        showNotice()
    }

    private fun watch() {
        isWatching = true
        scope.launch {
            parts.desk.view.collect {
                showNotice()
                delay(NOTICE_INTERVAL)
            }
        }
        scope.launch {
            parts.remote.view.collect {
                if (!it.isStopped) isAllowRefused = false
                showNotice()
            }
        }
        scope.launch { parts.clips.isAllowed.collect { showNotice() } }
        scope.launch {
            parts.upkeep.situation.map { it.needsService }.distinctUntilChanged().collectLatest { isNeeded ->
                while (!isNeeded) {
                    delay(STOP_DELAY)
                    stopSelf(lastStart)
                }
            }
        }
    }

    private fun showNotice() {
        val transfers = parts.desk.view.value.transfers
        notice.show(stateNow(transfers).copy(speed = meter.measure(SystemClock.elapsedRealtime(), transfers)))
    }

    private fun stateNow(transfers: List<TransferItem>) = NoticeState(
        NoticeContent.of(transfers), parts.remote.view.value, isAllowRefused = isAllowRefused, canSendClipboard = parts.clips.isAllowed.value
    )

    companion object {
        const val PAUSE = "io.github.hlgaukll.lazycontrol.PAUSE"
        const val RESUME = "io.github.hlgaukll.lazycontrol.RESUME"
        const val CANCEL = "io.github.hlgaukll.lazycontrol.CANCEL"
        const val STOP_CONTROL = "io.github.hlgaukll.lazycontrol.STOP_CONTROL"
        const val ALLOW_CONTROL = "io.github.hlgaukll.lazycontrol.ALLOW_CONTROL"
        const val STOP_RING = "io.github.hlgaukll.lazycontrol.STOP_RING"
        private const val STOP_LOOK = "io.github.hlgaukll.lazycontrol.STOP_LOOK"
        private const val LOOK_SWIPED = "io.github.hlgaukll.lazycontrol.LOOK_SWIPED"
        private const val NOTICE_INTERVAL = 1_000L
        private const val STOP_DELAY = 1_000L

        fun stopLook(context: Context, pcId: String): Intent = lookIntent(context, STOP_LOOK, pcId)

        fun lookSwiped(context: Context, pcId: String): Intent = lookIntent(context, LOOK_SWIPED, pcId)

        private fun lookIntent(context: Context, action: String, pcId: String): Intent =
            Intent(context, LinkService::class.java).setAction(action).setIdentifier(pcId)
    }
}
