package io.github.hlgaukll.lazycontrol.notices

import android.app.KeyguardManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.PowerManager
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

class ScreenLock(private val context: Context) : BroadcastReceiver() {
    private val power = context.getSystemService(PowerManager::class.java)
    private val keyguard = context.getSystemService(KeyguardManager::class.java)
    private val locked = MutableStateFlow(true)
    private val events = mapOf(
        Intent.ACTION_SCREEN_OFF to LockEvent.SCREEN_OFF,
        Intent.ACTION_SCREEN_ON to LockEvent.SCREEN_ON,
        Intent.ACTION_USER_PRESENT to LockEvent.USER_PRESENT
    )

    val isLocked: StateFlow<Boolean> = locked.asStateFlow()

    fun start() {
        val filter = IntentFilter()
        events.keys.forEach(filter::addAction)
        context.registerReceiver(this, filter)
        userIsHere()
    }

    fun check(): Boolean {
        follow(LockEvent.CHECK)
        return locked.value
    }

    fun userIsHere() = follow(LockEvent.USER_PRESENT)

    override fun onReceive(context: Context, intent: Intent) {
        events[intent.action]?.let(::follow)
    }

    private fun follow(event: LockEvent) = locked.update {
        event.isLockedAfter(it, LockFacts(power.isInteractive, keyguard.isKeyguardLocked, keyguard.isDeviceSecure))
    }
}
