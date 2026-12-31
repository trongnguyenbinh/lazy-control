package io.github.hlgaukll.lazycontrol.remote

import android.content.Context
import android.graphics.Color
import android.graphics.PointF
import android.graphics.drawable.GradientDrawable
import android.text.TextUtils
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.widget.Button
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import io.github.hlgaukll.lazycontrol.R
import kotlin.math.roundToInt

internal class SignBar(private val context: Context, name: String, guard: SignGuard, stop: () -> Unit, move: () -> Unit) {
    private val mark = ImageView(context).apply {
        setImageResource(R.drawable.ic_control)
        scaleType = ImageView.ScaleType.CENTER
    }

    val view: View = LinearLayout(context).apply {
        gravity = Gravity.CENTER_VERTICAL
        setPadding(pixels(4), pixels(4), pixels(8), pixels(4))
        background = GradientDrawable().apply {
            setColor(context.getColor(R.color.sign))
            cornerRadius = pixels(28).toFloat()
        }
        addView(mark, LinearLayout.LayoutParams(pixels(48), pixels(48)))
        addView(label(context.getString(R.string.control_sign, name)), LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f))
        addView(button(R.string.control_stop, stop) { guard.mayStop(it.rawX, it.rawY) })
        addView(button(R.string.control_move, move) { guard.mayMove() })
    }

    val emptyPoint: PointF?
        get() {
            if (!mark.isAttachedToWindow || !mark.isLaidOut || mark.width == 0) return null
            val corner = IntArray(2).also(mark::getLocationOnScreen)
            return PointF(corner[0] + mark.width / 2f, corner[1] + mark.height / 2f)
        }

    private fun label(text: String) = TextView(context).apply {
        this.text = text
        setTextColor(context.getColor(R.color.on_sign))
        textSize = TEXT_SIZE
        maxLines = 2
        maxWidth = pixels(320)
        ellipsize = TextUtils.TruncateAt.END
        accessibilityLiveRegion = View.ACCESSIBILITY_LIVE_REGION_POLITE
    }

    private fun button(text: Int, press: () -> Unit, accepts: (MotionEvent) -> Boolean) = Button(context).apply {
        setText(text)
        isAllCaps = false
        textSize = TEXT_SIZE
        setTextColor(context.getColor(R.color.on_sign))
        setBackgroundColor(Color.TRANSPARENT)
        minHeight = pixels(48)
        setOnClickListener { press() }
        setOnTouchListener { view, event ->
            if (event.actionMasked == MotionEvent.ACTION_DOWN && accepts(event)) view.performClick()
            true
        }
    }

    private fun pixels(size: Int) = (size * context.resources.displayMetrics.density).roundToInt()

    private companion object {
        const val TEXT_SIZE = 14f
    }
}
