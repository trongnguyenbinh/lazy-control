package io.github.hlgaukll.lazycontrol.remote

import android.content.Context
import android.graphics.PointF
import android.os.Build
import android.view.Gravity
import android.view.WindowInsets
import android.view.WindowManager.LayoutParams
import kotlin.math.roundToInt

internal class ControlSign(
    private val context: Context,
    private val guard: SignGuard,
    private val stop: () -> Unit,
    private val placed: (Boolean) -> Unit
) {
    private val window = OverlayWindow(context)
    private var name: String? = null
    private var bar: SignBar? = null
    private var isAtBottom = false

    val emptyPoint: PointF? get() = bar?.emptyPoint

    fun show(name: String) {
        if (this.name == name && bar != null) return
        this.name = name
        placeAgain()
    }

    fun placeAgain() {
        val shown = name ?: return
        val next = SignBar(context, shown, guard, stop, ::move)
        val isShown = window.show(next.view, params())
        bar = next.takeIf { isShown }
        placed(isShown)
    }

    fun hide() {
        name = null
        bar = null
        window.hide()
    }

    private fun move() {
        isAtBottom = !isAtBottom
        placeAgain()
    }

    private fun params() = OverlayWindow.params(
        LayoutParams.WRAP_CONTENT,
        LayoutParams.WRAP_CONTENT,
        LayoutParams.FLAG_NOT_TOUCH_MODAL or LayoutParams.FLAG_LAYOUT_IN_SCREEN or LayoutParams.FLAG_KEEP_SCREEN_ON
    ).apply {
        gravity = (if (isAtBottom) Gravity.BOTTOM else Gravity.TOP) or Gravity.CENTER_HORIZONTAL
        y = (MARGIN * context.resources.displayMetrics.density).roundToInt()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            fitInsetsTypes = WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout()
            isFitInsetsIgnoringVisibility = true
        }
    }

    private companion object {
        const val MARGIN = 8f
    }
}
