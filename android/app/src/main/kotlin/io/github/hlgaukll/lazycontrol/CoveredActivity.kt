package io.github.hlgaukll.lazycontrol

import android.view.MotionEvent
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.runtime.Composable
import io.github.hlgaukll.lazycontrol.pages.control.CoveredWhileControlled

abstract class CoveredActivity : ComponentActivity() {
    protected val parts: Parts by lazy { (application as LazyControlApplication).parts }
    protected val isControlled: Boolean get() = parts.remote.view.value.controller != null
    private var isCovered = false

    protected fun setCoveredContent(content: @Composable () -> Unit) = setContent {
        CoveredWhileControlled(parts.remote, { isCovered = it }, content)
    }

    override fun dispatchTouchEvent(event: MotionEvent): Boolean =
        isControlled && !isCovered || super.dispatchTouchEvent(event)
}
