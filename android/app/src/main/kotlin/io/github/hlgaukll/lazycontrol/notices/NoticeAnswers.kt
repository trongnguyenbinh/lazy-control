package io.github.hlgaukll.lazycontrol.notices

import android.app.KeyguardManager
import android.app.PendingIntent
import android.app.RemoteInput
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.service.notification.StatusBarNotification

class NoticeAnswers(private val context: Context, private val access: NoticeAccess) : NoticeActor {
    private val keyguard = context.getSystemService(KeyguardManager::class.java)

    override fun dismiss(key: String): Boolean = act(key) { posted ->
        if (posted.isClearable) access.listener.value?.cancelNotification(key)
        posted.isClearable
    }

    override fun reply(key: String, text: String): Boolean = act(key) { posted ->
        val action = replyActionOf(posted.notification) ?: return@act false
        val needsUnlocking = Build.VERSION.SDK_INT >= Build.VERSION_CODES.S && action.isAuthenticationRequired
        if (needsUnlocking && keyguard.isKeyguardLocked) return@act false
        val intent = Intent()
        val answers = Bundle()
        action.remoteInputs.filter { it.allowFreeFormInput }.forEach { answers.putCharSequence(it.resultKey, text) }
        RemoteInput.addResultsToIntent(action.remoteInputs, intent, answers)
        RemoteInput.setResultsSource(intent, RemoteInput.SOURCE_FREE_FORM_INPUT)
        action.actionIntent.send(context, 0, intent)
        true
    }

    private fun act(key: String, act: (StatusBarNotification) -> Boolean): Boolean = try {
        access.listener.value?.getActiveNotifications(arrayOf(key))?.firstOrNull()?.let(act) == true
    } catch (_: SecurityException) {
        false
    } catch (_: PendingIntent.CanceledException) {
        false
    }
}
