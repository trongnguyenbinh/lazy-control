package io.github.hlgaukll.lazycontrol.background

import android.net.Uri
import io.github.hlgaukll.lazycontrol.connection.Work
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class Upkeep(
    private val scope: CoroutineScope,
    private val starter: ServiceStarter,
    private val locks: AwakeLocks,
    isVisible: Flow<Boolean>,
    isStayingConnected: Flow<Boolean>,
    work: Flow<Work>,
    isControlled: Flow<Boolean>,
    isManaging: Flow<Boolean>,
    isLookedAt: Flow<Boolean>,
    isAnswering: Flow<Boolean>
) {
    private val preparing = Preparing(scope)
    private val service = MutableStateFlow(false)

    val isServiceRunning: StateFlow<Boolean> = service.asStateFlow()

    val situation: StateFlow<Situation> = combine(
        combine(isVisible, preparing.isOn, isStayingConnected, work, isControlled, ::Situation), isManaging, isLookedAt, isAnswering
    ) { now, isBusy, isSeen, isAsked -> now.copy(isManaging = isBusy, isLookedAt = isSeen, isAnswering = isAsked) }.stateIn(scope, SharingStarted.Eagerly, Situation())

    fun run() {
        scope.launch {
            combine(situation, isServiceRunning) { now, isRunning -> (now.needsService && !isRunning) to now.isVisible }
                .distinctUntilChanged()
                .collect { (isMissing, _) -> if (isMissing) starter.start() }
        }
        scope.launch {
            situation.map { it.keepsAwake }.distinctUntilChanged().collectLatest { if (it) stayAwake() else locks.release() }
        }
    }

    fun beginChoosing() {
        preparing.beginChoosing()
        starter.start()
    }

    fun endChoosing() = preparing.endChoosing()

    suspend fun <T> whileSending(granted: List<Uri>, isFolder: Boolean = false, send: suspend () -> T): T = preparing.during {
        starter.start(granted, isFolder)
        send()
    }

    fun serviceRuns(isRunning: Boolean) {
        service.value = isRunning
    }

    private suspend fun stayAwake() {
        while (true) {
            locks.hold(LOCK_LIMIT)
            delay(LOCK_LIMIT / 2)
        }
    }

    private companion object {
        const val LOCK_LIMIT = 600_000L
    }
}
