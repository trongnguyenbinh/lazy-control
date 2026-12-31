package io.github.hlgaukll.lazycontrol.background

import android.app.Activity
import android.app.Application
import android.os.Bundle
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class AppVisibility : Application.ActivityLifecycleCallbacks {
    private val visible = MutableStateFlow(false)
    private var started = 0

    val isVisible: StateFlow<Boolean> = visible.asStateFlow()

    override fun onActivityStarted(activity: Activity) = count(1)

    override fun onActivityStopped(activity: Activity) = count(-1)

    override fun onActivityCreated(activity: Activity, savedInstanceState: Bundle?) = Unit

    override fun onActivityResumed(activity: Activity) = Unit

    override fun onActivityPaused(activity: Activity) = Unit

    override fun onActivitySaveInstanceState(activity: Activity, outState: Bundle) = Unit

    override fun onActivityDestroyed(activity: Activity) = Unit

    private fun count(change: Int) {
        started += change
        visible.value = started > 0
    }
}
