package io.github.hlgaukll.lazycontrol.ring

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import io.github.hlgaukll.lazycontrol.MainActivity
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.background.LinkService

internal class RingNotice(private val context: Context) {
    private val manager = context.getSystemService(NotificationManager::class.java)
    private var shownName: String? = null

    fun show(pcName: String) {
        val channel = NotificationChannel(CHANNEL, context.getString(R.string.ringing_channel), NotificationManager.IMPORTANCE_HIGH)
        channel.setSound(null, null)
        manager.createNotificationChannel(channel)
        manager.notify(ID, build(pcName))
        shownName = pcName
    }

    fun hide() {
        shownName = null
        manager.cancel(ID)
    }

    fun languageChanged() {
        shownName?.let(::show)
    }

    private fun build(pcName: String): Notification {
        val stop = Intent(context, LinkService::class.java).setAction(LinkService.STOP_RING)
        val stopping = PendingIntent.getForegroundService(context, 0, stop, PendingIntent.FLAG_IMMUTABLE)
        val opening = PendingIntent.getActivity(context, 0, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val icon = Icon.createWithResource(context, R.drawable.ic_cancel)
        return Notification.Builder(context, CHANNEL)
            .setSmallIcon(R.drawable.ic_notice)
            .setColor(context.getColor(R.color.brand))
            .setContentTitle(context.getString(R.string.ringing_text, pcName))
            .setContentIntent(opening)
            .setCategory(Notification.CATEGORY_ALARM)
            .setVisibility(Notification.VISIBILITY_PUBLIC)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .addAction(Notification.Action.Builder(icon, context.getString(R.string.ringing_stop), stopping).build())
            .build()
    }

    private companion object {
        const val ID = 2
        const val CHANNEL = "ringing"
    }
}
