package io.github.hlgaukll.lazycontrol.notices

import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import io.github.hlgaukll.lazycontrol.LazyControlApplication

class NoticeListener : NotificationListenerService() {
    private val parts by lazy { (application as LazyControlApplication).parts }

    override fun onListenerConnected() {
        parts.access.connected(this)
        parts.feed.connected(this)
        parts.feed.filterChanged(currentInterruptionFilter)
    }

    override fun onListenerDisconnected() = parts.access.disconnected(this)

    override fun onDestroy() {
        parts.access.disconnected(this)
        super.onDestroy()
    }

    override fun onNotificationPosted(posted: StatusBarNotification, ranking: RankingMap) = parts.feed.posted(posted, ranking)

    override fun onNotificationRemoved(removed: StatusBarNotification) = parts.feed.removed(removed.key)

    override fun onInterruptionFilterChanged(interruptionFilter: Int) = parts.feed.filterChanged(interruptionFilter)
}
