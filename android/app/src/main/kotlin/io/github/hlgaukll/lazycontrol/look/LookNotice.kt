package io.github.hlgaukll.lazycontrol.look

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.drawable.Icon
import io.github.hlgaukll.lazycontrol.MainActivity
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.background.LinkService

class LookNotice(private val context: Context) : LookSign {
    private val manager = context.getSystemService(NotificationManager::class.java)
    private var shown = emptyList<Looker>()

    val canShow: Boolean
        get() = manager.areNotificationsEnabled() &&
            manager.getNotificationChannel(CHANNEL)?.importance != NotificationManager.IMPORTANCE_NONE

    fun prepare(changed: () -> Unit) {
        clear()
        prepareChannel()
        val filter = IntentFilter(NotificationManager.ACTION_APP_BLOCK_STATE_CHANGED)
        filter.addAction(NotificationManager.ACTION_NOTIFICATION_CHANNEL_BLOCK_STATE_CHANGED)
        val receiver = object : BroadcastReceiver() {
            override fun onReceive(context: Context, intent: Intent) = changed()
        }
        context.registerReceiver(receiver, filter)
    }

    @Synchronized
    override fun show(lookers: List<Looker>) {
        for (gone in shown - lookers.toSet()) manager.cancel(gone.id, ID)
        for (new in lookers - shown.toSet()) manager.notify(new.id, ID, build(new))
        shown = lookers
    }

    @Synchronized
    fun swiped(pcId: String) {
        shown.find { it.id == pcId }?.let { manager.notify(it.id, ID, build(it)) }
    }

    @Synchronized
    fun languageChanged() {
        prepareChannel()
        for (looker in shown) manager.notify(looker.id, ID, build(looker))
    }

    private fun clear() = manager.activeNotifications.filter { it.id == ID }.forEach { manager.cancel(it.tag, ID) }

    private fun prepareChannel() {
        val channel = NotificationChannel(CHANNEL, context.getString(R.string.photos_channel), NotificationManager.IMPORTANCE_LOW)
        manager.createNotificationChannel(channel)
    }

    private fun build(looker: Looker): Notification {
        val stop = LinkService.stopLook(context, looker.id)
        val stopping = PendingIntent.getForegroundService(context, 0, stop, PendingIntent.FLAG_IMMUTABLE)
        val swiping = PendingIntent.getForegroundService(context, 0, LinkService.lookSwiped(context, looker.id), PendingIntent.FLAG_IMMUTABLE)
        val opening = PendingIntent.getActivity(context, 0, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val icon = Icon.createWithResource(context, R.drawable.ic_cancel)
        return Notification.Builder(context, CHANNEL)
            .setSmallIcon(R.drawable.ic_notice)
            .setColor(context.getColor(R.color.brand))
            .setContentTitle(context.getString(R.string.photos_looking, looker.name))
            .setContentIntent(opening)
            .setDeleteIntent(swiping)
            .setVisibility(Notification.VISIBILITY_PUBLIC)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .addAction(Notification.Action.Builder(icon, context.getString(R.string.photos_stop), stopping).build())
            .build()
    }

    private companion object {
        const val ID = 4
        const val CHANNEL = "looking"
    }
}
