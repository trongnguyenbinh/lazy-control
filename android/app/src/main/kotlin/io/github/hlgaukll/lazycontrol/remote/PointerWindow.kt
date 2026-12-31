package io.github.hlgaukll.lazycontrol.remote

import android.content.Context
import android.os.Build
import android.view.Gravity
import android.view.WindowManager.LayoutParams
import android.widget.ImageView
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.control.Point
import kotlin.math.roundToInt

internal class PointerWindow(private val context: Context) {
    private val window = OverlayWindow(context)
    private var params: LayoutParams? = null

    fun show(point: Point?) {
        if (point == null) return hide()
        val density = context.resources.displayMetrics.density
        val isNew = params == null
        val current = params ?: paramsFor((SIZE * density).roundToInt())
        current.x = (point.x - TIP * density).roundToInt()
        current.y = (point.y - TIP * density).roundToInt()
        params = current
        if (isNew) raise() else window.move(current)
    }

    fun raise() {
        params?.let { window.show(ImageView(context).apply { setImageResource(R.drawable.pointer) }, it) }
    }

    fun hide() {
        params = null
        window.hide()
    }

    private fun paramsFor(size: Int): LayoutParams {
        val flags = LayoutParams.FLAG_NOT_TOUCHABLE or LayoutParams.FLAG_LAYOUT_NO_LIMITS or LayoutParams.FLAG_LAYOUT_IN_SCREEN
        return OverlayWindow.params(size, size, flags).apply {
            gravity = Gravity.TOP or Gravity.START
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                fitInsetsTypes = 0
                layoutInDisplayCutoutMode = LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
            } else {
                layoutInDisplayCutoutMode = LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
            }
        }
    }

    private companion object {
        const val SIZE = 24f
        const val TIP = 2f
    }
}
