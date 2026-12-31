package io.github.hlgaukll.lazycontrol.background

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import android.os.Build
import android.text.format.Formatter
import io.github.hlgaukll.lazycontrol.MainActivity
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.SendClipboardActivity
import io.github.hlgaukll.lazycontrol.control.ControlView

internal class TransferNotice(private val context: Context) {
    private val manager = context.getSystemService(NotificationManager::class.java)

    fun prepareChannel() {
        val name = context.getString(R.string.notice_channel)
        manager.createNotificationChannel(NotificationChannel(CHANNEL, name, NotificationManager.IMPORTANCE_LOW))
    }

    fun show(state: NoticeState) = manager.notify(ID, build(state))

    fun build(state: NoticeState): Notification = state.control.controller?.let { controlled(it.name) } ?: transfers(state)

    private fun controlled(name: String): Notification = common(context.getString(R.string.control_sign, name))
        .setCategory(Notification.CATEGORY_SERVICE)
        .addAction(action(LinkService.STOP_CONTROL, R.drawable.ic_cancel, R.string.control_stop).build())
        .build()

    private fun transfers(state: NoticeState): Notification {
        val content = state.content
        val stopText = stopTextFor(state.control, state.isAllowRefused)
        val builder = common(titleOf(content))
            .setContentIntent(openApp())
            .setCategory(if (content.hasTransfers) Notification.CATEGORY_PROGRESS else Notification.CATEGORY_SERVICE)
        if (!content.hasTransfers) {
            if (stopText != null) builder.setContentText(context.getString(stopText)).addAction(allowAgain())
            if (state.offersClipboard) builder.addAction(sendClipboard())
            return builder.build()
        }
        if (content.totalBytes > 0) {
            builder.setProgress(PROGRESS_STEPS, (content.doneBytes.toDouble() / content.totalBytes * PROGRESS_STEPS).toInt(), false)
            builder.setContentText(progressOf(content))
        }
        if (content.kind == NoticeKind.RUNNING && state.speed > 0) builder.setSubText(context.getString(R.string.notice_speed, sizeOf(state.speed)))
        if (content.canPause) builder.addAction(action(LinkService.PAUSE, R.drawable.ic_pause, R.string.files_pause).build())
        if (content.canResume) builder.addAction(action(LinkService.RESUME, R.drawable.ic_resume, R.string.files_resume).build())
        if (content.canCancel) builder.addAction(action(LinkService.CANCEL, R.drawable.ic_cancel, R.string.cancel).build())
        return builder.build()
    }

    private fun common(title: String) = Notification.Builder(context, CHANNEL)
        .setSmallIcon(R.drawable.ic_notice)
        .setColor(context.getColor(R.color.brand))
        .setContentTitle(title)
        .setOngoing(true)
        .setOnlyAlertOnce(true)

    private fun allowAgain(): Notification.Action {
        val label = R.string.control_allow_again
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.S) return action(openApp(), R.drawable.ic_control, label).build()
        return action(LinkService.ALLOW_CONTROL, R.drawable.ic_control, label).setAuthenticationRequired(true).build()
    }

    private fun sendClipboard() =
        action(SendClipboardActivity.openedFrom(context), R.drawable.ic_clipboard, R.string.clipboard_send).build()

    private fun stopTextFor(control: ControlView, isAllowRefused: Boolean): Int? = when {
        !control.isStopped -> null
        isAllowRefused -> R.string.control_not_yet
        else -> R.string.control_stopped
    }

    private fun titleOf(content: NoticeContent): String = when (content.kind) {
        NoticeKind.READY -> context.getString(R.string.notice_ready)
        NoticeKind.WAITING -> context.getString(R.string.notice_waiting)
        NoticeKind.PAUSED -> context.getString(R.string.notice_paused)
        NoticeKind.RUNNING -> context.resources.getQuantityString(R.plurals.notice_running, content.count, content.count)
    }

    private fun progressOf(content: NoticeContent) =
        context.getString(R.string.files_progress, sizeOf(content.doneBytes), sizeOf(content.totalBytes))

    private fun sizeOf(bytes: Long) = Formatter.formatShortFileSize(context, bytes)

    private fun openApp(): PendingIntent {
        val intent = Intent(context, MainActivity::class.java)
        return PendingIntent.getActivity(context, 0, intent, PendingIntent.FLAG_IMMUTABLE)
    }

    private fun action(name: String, icon: Int, label: Int): Notification.Action.Builder {
        val intent = Intent(context, LinkService::class.java).setAction(name)
        val pending = PendingIntent.getForegroundService(context, 0, intent, PendingIntent.FLAG_IMMUTABLE)
        return action(pending, icon, label)
    }

    private fun action(pending: PendingIntent, icon: Int, label: Int) =
        Notification.Action.Builder(Icon.createWithResource(context, icon), context.getString(label), pending)

    companion object {
        const val ID = 1
        private const val CHANNEL = "transfers"
        private const val PROGRESS_STEPS = 1000
    }
}
