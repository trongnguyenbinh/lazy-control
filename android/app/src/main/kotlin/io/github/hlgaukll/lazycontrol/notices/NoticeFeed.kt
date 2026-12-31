package io.github.hlgaukll.lazycontrol.notices

import android.app.NotificationManager
import android.os.Process
import android.service.notification.NotificationListenerService
import android.service.notification.NotificationListenerService.RankingMap
import android.service.notification.StatusBarNotification
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.launch

class NoticeFeed(
    private val scope: CoroutineScope, private val access: NoticeAccess, private val source: NoticeSource, private val reader: NoticeReader,
    private val apps: PostingApps
) {
    private val work = Dispatchers.Default.limitedParallelism(1)
    private val quiet = MutableStateFlow(false)
    private var isFeeding = false

    val isQuiet: StateFlow<Boolean> = quiet.asStateFlow()

    suspend fun run(isNeeded: Flow<Boolean>) {
        combine(access.listener, isNeeded) { listener, needed -> listener.takeIf { needed } }.distinctUntilChanged().collect { listener ->
            isFeeding = listener != null
            scope.launch(work) { if (listener == null) source.accessLost() else begin(listener) }
        }
    }

    fun connected(listener: NotificationListenerService) {
        try {
            listener.activeNotifications.orEmpty().forEach(::remember)
        } catch (_: SecurityException) {
            return
        }
    }

    fun posted(posted: StatusBarNotification, ranking: RankingMap) {
        remember(posted)
        if (!isFeeding) return
        scope.launch(work) {
            val notice = reader.read(posted, ranking)
            if (notice == null) source.removed(posted.key) else source.posted(notice)
        }
    }

    fun removed(key: String) {
        if (isFeeding) scope.launch(work) { source.removed(key) }
    }

    fun filterChanged(filter: Int) {
        quiet.value = filter != NotificationManager.INTERRUPTION_FILTER_ALL && filter != NotificationManager.INTERRUPTION_FILTER_UNKNOWN
    }

    private fun remember(posted: StatusBarNotification) {
        if (posted.user == Process.myUserHandle()) apps.add(posted.packageName)
    }

    private fun begin(listener: NotificationListenerService) {
        try {
            val present = listener.activeNotifications.orEmpty().sortedBy { it.postTime }
            val ranking = listener.currentRanking
            source.accessGiven(present.mapNotNull { reader.read(it, ranking) })
        } catch (_: SecurityException) {
            source.accessLost()
        }
    }
}
