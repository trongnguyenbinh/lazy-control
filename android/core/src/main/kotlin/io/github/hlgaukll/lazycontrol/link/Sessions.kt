package io.github.hlgaukll.lazycontrol.link

import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

internal class Sessions(private val ownId: String) {
    private val current = MutableStateFlow(emptyMap<String, Session>())
    private val views = MutableStateFlow(emptyMap<String, ConnectedPc>())
    private val shown = MutableStateFlow(emptyList<ConnectedPc>())
    private val counts = HashMap<String, Int>()

    val connected: StateFlow<List<ConnectedPc>> = shown.asStateFlow()

    fun find(id: String): Session? = current.value[id]

    @Synchronized
    fun countOf(id: String): Int = counts[id] ?: 0

    suspend fun awaitControlSent(): Unit = coroutineScope {
        current.value.values.filter { it.isRunning }.forEach { launch { it.awaitControlSent() } }
    }

    suspend fun awaitNone(id: String) {
        current.first { id !in it }
    }

    suspend fun hold(session: Session, use: suspend () -> Unit) {
        val old = put(session)
        if (old === session) return
        try {
            old?.stop(SessionReplacedException())
            old?.gone?.await()
            session.whileRunning { use() }
        } finally {
            remove(session)
        }
    }

    @Synchronized
    fun show(session: Session) {
        if (find(session.pcId) !== session) return
        views.update { it + (session.pcId to session.view) }
        publish()
    }

    @Synchronized
    private fun put(session: Session): Session? {
        val old = find(session.pcId)
        if (old != null && isOpenedByLower(old) && !isOpenedByLower(session)) return session
        current.update { it + (session.pcId to session) }
        counts[session.pcId] = countOf(session.pcId) + 1
        views.update { it - session.pcId }
        publish()
        return old
    }

    @Synchronized
    private fun remove(session: Session) {
        session.end()
        if (find(session.pcId) !== session) return
        current.update { it - session.pcId }
        views.update { it - session.pcId }
        publish()
    }

    private fun publish() {
        shown.value = views.value.values.sortedWith(compareBy(ConnectedPc::name, ConnectedPc::id))
    }

    private fun isOpenedByLower(session: Session) = session.isOwn == (ownId < session.pcId)
}
