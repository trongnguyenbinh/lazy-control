package io.github.hlgaukll.lazycontrol

import android.os.Bundle
import androidx.activity.enableEdgeToEdge
import io.github.hlgaukll.lazycontrol.pages.App

class MainActivity : CoveredActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        setCoveredContent { App(parts) }
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        parts.steering.setFocused(hasFocus)
    }
}
