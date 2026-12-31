package io.github.hlgaukll.lazycontrol.notices

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import android.os.Build
import io.github.hlgaukll.lazycontrol.MainActivity
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture

internal class NoticePoster(private val context: Context) {
    private val manager = context.getSystemService(NotificationManager::class.java)

    fun clear() = manager.activeNotifications.filter { it.id == ID }.forEach { manager.cancel(it.tag, ID) }

    fun cancel(key: String) = manager.cancel(key, ID)

    fun post(posting: Posting, isLoud: Boolean, picture: SmallPicture?) {
        prepareChannels()
        val builder = Notification.Builder(context, if (isLoud) LOUD else QUIET)
            .setSmallIcon(R.drawable.ic_notice)
            .setColor(context.getColor(R.color.brand))
            .setVisibility(if ((posting as? Posting.Text)?.isSecret == true) Notification.VISIBILITY_SECRET else Notification.VISIBILITY_PRIVATE)
            .setPublicVersion(withoutText(posting))
            .setGroup(posting.pcId)
            .setOnlyAlertOnce(!isLoud)
            .setContentIntent(openApp())
        when (posting) {
            is Posting.Text -> fill(builder, posting, picture)
            is Posting.Summary -> builder.setContentTitle(posting.pcName).setContentText(countOf(posting.count)).setGroupSummary(true)
                .setGroupAlertBehavior(Notification.GROUP_ALERT_CHILDREN)
            is Posting.Cover -> builder.setContentTitle(context.getString(R.string.notices_cover, posting.pcName, countOf(posting.count)))
                .setContentText(posting.apps.joinToString())
        }
        manager.notify(posting.key, ID, builder.build())
    }

    private fun withoutText(posting: Posting) = Notification.Builder(context, QUIET).setSmallIcon(R.drawable.ic_notice)
        .setColor(context.getColor(R.color.brand)).setContentTitle(context.getString(R.string.notices_channel)).setContentText(posting.pcName).build()

    private fun fill(builder: Notification.Builder, posting: Posting.Text, picture: SmallPicture?) {
        val notice = posting.notice
        val title = notice.title?.let { context.getString(R.string.notices_app_and_title, notice.app, it) } ?: notice.app
        builder.setSubText(posting.pcName).setContentTitle(title).setContentText(notice.text).setWhen(notice.time).setShowWhen(true)
            .setStyle(Notification.BigTextStyle().bigText(notice.text))
            .setDeleteIntent(NoticeButtons.swiped(context, posting.pcId, notice.id))
            .addAction(dismissAction(posting))
        picture?.let(::bitmapOf)?.let(builder::setLargeIcon)
    }

    private fun dismissAction(posting: Posting.Text): Notification.Action {
        val icon = Icon.createWithResource(context, R.drawable.ic_cancel)
        val pending = NoticeButtons.dismiss(context, posting.pcId, posting.notice.id)
        val action = Notification.Action.Builder(icon, context.getString(R.string.notices_dismiss), pending)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) action.setAuthenticationRequired(true)
        return action.build()
    }

    private fun prepareChannels() {
        val loud = NotificationChannel(LOUD, context.getString(R.string.notices_channel), NotificationManager.IMPORTANCE_DEFAULT)
        val quiet = NotificationChannel(QUIET, context.getString(R.string.notices_channel_quiet), NotificationManager.IMPORTANCE_LOW)
        manager.createNotificationChannels(listOf(loud, quiet))
    }

    private fun countOf(count: Int) = context.resources.getQuantityString(R.plurals.notices_count, count, count)

    private fun openApp(): PendingIntent =
        PendingIntent.getActivity(context, 0, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)

    private companion object {
        const val ID = 3
        const val LOUD = "pc_notices"
        const val QUIET = "pc_notices_quiet"
    }
}
