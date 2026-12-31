package io.github.hlgaukll.lazycontrol

import android.app.Application
import android.content.res.Configuration
import android.os.SystemClock
import io.github.hlgaukll.lazycontrol.background.AppVisibility
import io.github.hlgaukll.lazycontrol.clip.PictureShelf

class LazyControlApplication : Application() {
    lateinit var parts: Parts
        private set

    val pictures = PictureShelf(SystemClock::elapsedRealtime)

    override fun onCreate() {
        super.onCreate()
        val visibility = AppVisibility()
        registerActivityLifecycleCallbacks(visibility)
        parts = Parts(this, visibility, pictures)
        parts.start()
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        parts.languageChanged()
    }
}
