package io.github.hlgaukll.lazycontrol

import android.content.Intent
import android.os.Bundle
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.runtime.getValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import io.github.hlgaukll.lazycontrol.pages.share.ShareModel
import io.github.hlgaukll.lazycontrol.pages.share.SharePage
import io.github.hlgaukll.lazycontrol.share.SharedContent

class ShareActivity : CoveredActivity() {
    private var isWithheld = false
    private val model by viewModels<ShareModel> {
        viewModelFactory { initializer { parts.shareModel(contentOf(intent, isWithheld)) } }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        isWithheld = savedInstanceState?.getBoolean(WITHHELD, true) ?: isControlled
        setCoveredContent {
            val state by model.state.collectAsStateWithLifecycle()
            SharePage(state, model, parts.messages, ::finish)
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        model.take(contentOf(intent, isControlled))
        isWithheld = isWithheld || isControlled
    }

    override fun onSaveInstanceState(outState: Bundle) {
        super.onSaveInstanceState(outState)
        outState.putBoolean(WITHHELD, isWithheld)
    }

    private fun contentOf(intent: Intent, isWithheld: Boolean): SharedContent =
        if (isWithheld) SharedContent.withheld() else SharedContent.read(intent, parts.shareCheck)

    private companion object {
        const val WITHHELD = "withheld"
    }
}
