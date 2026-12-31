package io.github.hlgaukll.lazycontrol.notices

import android.app.Notification
import android.app.NotificationManager
import android.os.Build
import android.os.Bundle
import android.os.Process
import android.service.notification.NotificationListenerService.Ranking
import android.service.notification.NotificationListenerService.RankingMap
import android.service.notification.StatusBarNotification
import androidx.core.os.BundleCompat

class NoticeReader(private val ownPackage: String, private val apps: AppFacts) {
    fun read(posted: StatusBarNotification, ranking: RankingMap?): LocalNotice? = try {
        val rank = Ranking().takeIf { ranking?.getRanking(posted.key, it) == true }
        if (factsOf(posted, rank).mayLeave) noticeOf(posted, rank) else null
    } catch (_: RuntimeException) {
        null
    }

    private fun noticeOf(posted: StatusBarNotification, rank: Ranking?): LocalNotice {
        val notification = posted.notification
        val extras = notification.extras
        val lines = extras.getCharSequenceArray(Notification.EXTRA_TEXT_LINES).orEmpty().toList()
        return LocalNotice(
            posted.key,
            apps.nameOf(posted.packageName),
            posted.packageName,
            extras.getCharSequence(Notification.EXTRA_TITLE)?.toString(),
            NoticeFacts.textOf(extras.getCharSequence(Notification.EXTRA_TEXT), extras.getCharSequence(Notification.EXTRA_BIG_TEXT), lines),
            posted.postTime,
            rank != null && rank.importance < NotificationManager.IMPORTANCE_DEFAULT,
            notification.flags and Notification.FLAG_ONLY_ALERT_ONCE != 0,
            replyActionOf(notification) != null,
            apps.iconOf(posted.packageName),
            otherTextsOf(notification, lines)
        )
    }

    private fun otherTextsOf(notification: Notification, lines: List<CharSequence?>): List<String> {
        val extras = notification.extras
        val messages = listOf(Notification.EXTRA_MESSAGES, Notification.EXTRA_HISTORIC_MESSAGES)
            .flatMap { BundleCompat.getParcelableArray(extras, it, Bundle::class.java).orEmpty().toList() }
            .map { (it as? Bundle)?.getCharSequence(MESSAGE_TEXT) }
        val all = textKeys.map { extras.getCharSequence(it) } + lines + messages + notification.tickerText +
            notification.actions.orEmpty().map { it.title }
        return all.filterNotNull().map { it.toString() }
    }

    private fun factsOf(posted: StatusBarNotification, rank: Ranking?): NoticeFacts {
        val notification = posted.notification
        val extras = notification.extras
        return NoticeFacts(
            notification.flags,
            notification.visibility,
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) rank?.lockscreenVisibilityOverride else null,
            rank?.channel?.lockscreenVisibility,
            notification.category,
            extras.getString(Notification.EXTRA_TEMPLATE),
            posted.packageName == ownPackage,
            posted.user != Process.myUserHandle(),
            extras.getInt(Notification.EXTRA_PROGRESS_MAX) > 0 || extras.getBoolean(Notification.EXTRA_PROGRESS_INDETERMINATE),
            extras.containsKey(Notification.EXTRA_MEDIA_SESSION)
        )
    }

    private companion object {
        const val MESSAGE_TEXT = "text"
        val textKeys = listOf(
            Notification.EXTRA_TITLE_BIG, Notification.EXTRA_CONVERSATION_TITLE, Notification.EXTRA_TEXT, Notification.EXTRA_BIG_TEXT,
            Notification.EXTRA_SUB_TEXT, Notification.EXTRA_INFO_TEXT, Notification.EXTRA_SUMMARY_TEXT
        )
    }
}

internal fun replyActionOf(notification: Notification): Notification.Action? =
    notification.actions.orEmpty().find { action -> action.actionIntent != null && action.remoteInputs.orEmpty().any { it.allowFreeFormInput } }
