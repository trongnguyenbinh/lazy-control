package io.github.hlgaukll.lazycontrol.playing

import android.content.ComponentName
import android.content.Context
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.os.Handler
import android.os.Looper
import io.github.hlgaukll.lazycontrol.notices.AppFacts
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class PlayerWatch(private val context: Context, private val component: ComponentName, private val apps: AppFacts) : PlayerActor {
    private val manager = context.getSystemService(MediaSessionManager::class.java)
    private val handler = Handler(Looper.getMainLooper())
    private val work = Dispatchers.Default.limitedParallelism(1)
    private val changes = Channel<Unit>(Channel.CONFLATED)
    private val listener = MediaSessionManager.OnActiveSessionsChangedListener { replace(it.orEmpty()) }

    @Volatile
    private var sessions = emptyList<WatchedSession>()

    @Volatile
    private var chosen: WatchedSession? = null

    suspend fun run(source: PlayerSource, hasAccess: Flow<Boolean>, hidden: Flow<Set<String>>): Unit = coroutineScope {
        launch { hasAccess.distinctUntilChanged().collect(source::accessChanged) }
        combine(source.isWatched, hasAccess) { isWatched, isGiven -> isWatched && isGiven }.distinctUntilChanged().collectLatest { isNeeded ->
            if (isNeeded) watch(source, hidden)
        }
    }

    override fun act(action: PlayerAction, position: Int?) {
        val controls = chosen?.controller?.transportControls ?: return
        when (action) {
            PlayerAction.PLAY -> controls.play()
            PlayerAction.PAUSE -> controls.pause()
            PlayerAction.NEXT -> controls.skipToNext()
            PlayerAction.PREVIOUS -> controls.skipToPrevious()
            PlayerAction.SEEK -> position?.let { controls.seekTo(it.toLong()) }
        }
    }

    private suspend fun watch(source: PlayerSource, hidden: Flow<Set<String>>) {
        try {
            manager.addOnActiveSessionsChangedListener(listener, component, handler)
            replace(manager.getActiveSessions(component))
            hidden.distinctUntilChanged().collectLatest { ids ->
                tell(source, ids)
                for (change in changes) tell(source, ids)
            }
        } catch (_: SecurityException) {
            source.changed(null)
        } finally {
            manager.removeOnActiveSessionsChangedListener(listener)
            replace(emptyList())
            chosen = null
            source.changed(null)
        }
    }

    private suspend fun tell(source: PlayerSource, hidden: Set<String>) = withContext(work) {
        val session = sessions.find { it.motion != PlayerMotion.NONE && it.controller.packageName !in hidden }
        chosen = session
        source.changed(session?.read())
    }

    private fun replace(controllers: List<MediaController>) {
        val old = sessions.associateBy { it.controller.sessionToken }
        val now = controllers.filter { it.packageName != context.packageName }
            .map { old[it.sessionToken] ?: WatchedSession(it, apps) { changes.trySend(Unit) } }
        now.filter { it !in old.values }.forEach { it.start(handler) }
        old.values.filter { it !in now }.forEach { it.stop() }
        sessions = now
        changes.trySend(Unit)
    }
}
