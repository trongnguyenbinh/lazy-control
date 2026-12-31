package io.github.hlgaukll.lazycontrol.remote

import android.content.Context
import android.graphics.Point
import android.hardware.display.DisplayManager
import android.os.Handler
import android.os.Looper
import android.view.Display
import android.view.ViewConfiguration
import io.github.hlgaukll.lazycontrol.control.Screen

internal class ScreenWatch(private val context: Context, private val changed: (Screen) -> Unit) : DisplayManager.DisplayListener {
    private val displays = context.getSystemService(DisplayManager::class.java)
    private var last: Screen? = null

    fun start(): Screen {
        displays.registerDisplayListener(this, Handler(Looper.getMainLooper()))
        return read().also { last = it }
    }

    fun stop() = displays.unregisterDisplayListener(this)

    fun check() {
        val screen = read()
        if (screen == last) return
        last = screen
        changed(screen)
    }

    override fun onDisplayChanged(displayId: Int) {
        if (displayId == Display.DEFAULT_DISPLAY) check()
    }

    override fun onDisplayAdded(displayId: Int) = Unit

    override fun onDisplayRemoved(displayId: Int) = Unit

    private fun read(): Screen {
        val size = Point()
        @Suppress("DEPRECATION")
        displays.getDisplay(Display.DEFAULT_DISPLAY)?.getRealSize(size)
        val metrics = context.resources.displayMetrics
        val width = size.x.takeIf { it > 0 } ?: metrics.widthPixels
        val height = size.y.takeIf { it > 0 } ?: metrics.heightPixels
        return Screen(width, height, metrics.density.toDouble(), ViewConfiguration.getLongPressTimeout().toLong())
    }
}
