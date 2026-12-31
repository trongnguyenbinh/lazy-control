package io.github.hlgaukll.lazycontrol.remote

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.InputMethod
import android.content.Intent
import android.content.res.Configuration
import android.os.Build
import android.view.accessibility.AccessibilityEvent
import androidx.annotation.RequiresApi
import io.github.hlgaukll.lazycontrol.LazyControlApplication

class ControlService : AccessibilityService() {
    private val remote by lazy { (application as LazyControlApplication).parts.remote }
    private var presence: ControlPresence? = null
    private var texts: TextStage? = null

    override fun onServiceConnected() {
        end()
        presence = ControlPresence(this, remote).apply { begin(texts) }
    }

    @RequiresApi(Build.VERSION_CODES.TIRAMISU)
    override fun onCreateInputMethod(): InputMethod = FieldInputMethod(this, remote).also {
        texts = it
        if (presence != null) remote.openTyping(it)
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        presence?.checkScreen()
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent) = Unit

    override fun onInterrupt() = Unit

    override fun onUnbind(intent: Intent): Boolean {
        end()
        return false
    }

    override fun onDestroy() {
        end()
        super.onDestroy()
    }

    private fun end() {
        presence?.end()
        presence = null
    }
}
