package io.github.hlgaukll.lazycontrol

import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Bundle
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.runtime.getValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import io.github.hlgaukll.lazycontrol.pages.clipboard.SendClipboardModel
import io.github.hlgaukll.lazycontrol.pages.clipboard.SendClipboardPage

class SendClipboardActivity : CoveredActivity() {
    private val model by viewModels<SendClipboardModel> { viewModelFactory { initializer { parts.sendClipboardModel() } } }

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        if (savedInstanceState == null) model.request()
        setCoveredContent {
            val state by model.state.collectAsStateWithLifecycle()
            SendClipboardPage(state, parts.messages, ::request, ::finish)
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        request()
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) model.windowFocused()
    }

    private fun request() {
        model.request()
        if (hasWindowFocus()) model.windowFocused()
    }

    companion object {
        fun intent(context: Context): Intent = Intent(context, SendClipboardActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)

        fun openedFrom(context: Context): PendingIntent = PendingIntent.getActivity(context, 0, intent(context), PendingIntent.FLAG_IMMUTABLE)
    }
}
