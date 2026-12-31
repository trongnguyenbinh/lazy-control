package io.github.hlgaukll.lazycontrol.notices

import android.app.ActivityManager
import android.app.NotificationManager
import android.content.ComponentName
import android.content.Context
import android.os.Build
import android.service.notification.NotificationListenerService
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class NoticeAccess(context: Context) {
    private val manager = context.getSystemService(NotificationManager::class.java)
    private val activities = context.getSystemService(ActivityManager::class.java)
    private val current = MutableStateFlow<NotificationListenerService?>(null)
    val component = ComponentName(context, NoticeListener::class.java)
    val listener: StateFlow<NotificationListenerService?> = current.asStateFlow()

    val isSupported: Boolean get() = Build.VERSION.SDK_INT > Build.VERSION_CODES.Q || !activities.isLowRamDevice
    private val isGiven: Boolean get() = manager.isNotificationListenerAccessGranted(component)

    fun connected(service: NotificationListenerService) {
        current.value = service
    }

    fun disconnected(service: NotificationListenerService) {
        if (current.compareAndSet(service, null)) askAgain()
    }

    fun check(): Boolean {
        if (current.value == null) askAgain()
        return isGiven
    }

    private fun askAgain() {
        if (isGiven) NotificationListenerService.requestRebind(component)
    }
}
