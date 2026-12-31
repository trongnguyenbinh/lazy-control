package io.github.hlgaukll.lazycontrol.notices

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.net.Uri
import io.github.hlgaukll.lazycontrol.LazyControlApplication

class NoticeButtons : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val parts = (context.applicationContext as LazyControlApplication).parts
        val (pcId, number) = intent.data?.schemeSpecificPart?.split('/')?.takeIf { it.size == 2 } ?: return
        val id = number.toIntOrNull() ?: return
        when (intent.action) {
            SWIPED -> parts.pcNotices.swiped(Posting.keyOf(pcId, id))
            DISMISS -> if (parts.remote.view.value.controller == null) parts.notices.dismiss(pcId, id)
        }
    }

    companion object {
        private const val SCHEME = "notice"
        private const val DISMISS = "io.github.hlgaukll.lazycontrol.DISMISS_NOTICE"
        private const val SWIPED = "io.github.hlgaukll.lazycontrol.SWIPED_NOTICE"

        internal fun dismiss(context: Context, pcId: String, id: Int) = pending(context, DISMISS, pcId, id)

        internal fun swiped(context: Context, pcId: String, id: Int) = pending(context, SWIPED, pcId, id)

        private fun pending(context: Context, action: String, pcId: String, id: Int): PendingIntent {
            val intent = Intent(context, NoticeButtons::class.java).setAction(action).setData(Uri.fromParts(SCHEME, "$pcId/$id", null))
            return PendingIntent.getBroadcast(context, 0, intent, PendingIntent.FLAG_IMMUTABLE)
        }
    }
}
