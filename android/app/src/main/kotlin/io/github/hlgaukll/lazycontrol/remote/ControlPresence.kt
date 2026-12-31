package io.github.hlgaukll.lazycontrol.remote

import android.accessibilityservice.AccessibilityService
import io.github.hlgaukll.lazycontrol.control.Screen
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.android.awaitFrame
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.launch

internal class ControlPresence(service: AccessibilityService, private val remote: RemoteControl) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val pointer = PointerWindow(service)
    private val guard = SignGuard { remote.cancelling.value.isNotEmpty() }
    private val sign = ControlSign(service, guard, remote::stop, ::signPlaced)
    private val lock = LockWatch(service, remote.device::lockChanged)
    private val screen = ScreenWatch(service, ::turnTo)
    private val stage = TouchStage(service, scope, ActionStage(service), guard) { sign.emptyPoint }

    fun begin(texts: TextStage?) {
        if (texts != null) remote.openTyping(texts)
        remote.open(stage, screen.start(), lock.isLocked)
        lock.start()
        scope.launch { followPointer() }
        scope.launch {
            combine(remote.view, remote.cancelling) { view, cancelling -> view.controller?.name to cancelling.isNotEmpty() }
                .distinctUntilChanged()
                .collectLatest { (name, isCancelling) -> showSign(name, isCancelling) }
        }
        scope.launch { remote.isControlled.collectLatest { if (it) watchLock() } }
    }

    fun checkScreen() = screen.check()

    fun end() {
        stage.release()
        lock.stop()
        screen.stop()
        remote.close()
        scope.cancel()
        pointer.hide()
        sign.hide()
    }

    private fun turnTo(screen: Screen) {
        sign.placeAgain()
        remote.device.screenChanged(screen)
    }

    private fun signPlaced(isShown: Boolean) = if (isShown) pointer.raise() else remote.breakOff()

    private suspend fun followPointer() {
        remote.device.pointer.collect {
            pointer.show(it)
            awaitFrame()
        }
    }

    private suspend fun showSign(name: String?, isCancelling: Boolean) {
        if (name != null) return sign.show(name)
        delay(if (isCancelling) CANCEL_LIMIT else REST)
        sign.hide()
    }

    private suspend fun watchLock() {
        while (true) {
            lock.check()
            delay(LOCK_INTERVAL)
        }
    }

    private companion object {
        const val LOCK_INTERVAL = 500L
        const val CANCEL_LIMIT = 1_000L
        const val REST = 100L
    }
}
