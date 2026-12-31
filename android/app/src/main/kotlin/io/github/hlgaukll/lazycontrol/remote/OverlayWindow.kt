package io.github.hlgaukll.lazycontrol.remote

import android.content.Context
import android.graphics.PixelFormat
import android.view.View
import android.view.WindowManager
import android.view.WindowManager.LayoutParams

internal class OverlayWindow(context: Context) {
    private val manager = context.getSystemService(WindowManager::class.java)
    private var shown: View? = null

    fun show(view: View, params: LayoutParams): Boolean {
        hide()
        try {
            manager.addView(view, params)
        } catch (_: WindowManager.BadTokenException) {
            return false
        } catch (_: WindowManager.InvalidDisplayException) {
            return false
        }
        shown = view
        return true
    }

    fun move(params: LayoutParams) {
        shown?.let { manager.updateViewLayout(it, params) }
    }

    fun hide() {
        shown?.let(manager::removeView)
        shown = null
    }

    companion object {
        fun params(width: Int, height: Int, flags: Int) = LayoutParams(
            width, height, LayoutParams.TYPE_ACCESSIBILITY_OVERLAY, flags or LayoutParams.FLAG_NOT_FOCUSABLE, PixelFormat.TRANSLUCENT
        )
    }
}
