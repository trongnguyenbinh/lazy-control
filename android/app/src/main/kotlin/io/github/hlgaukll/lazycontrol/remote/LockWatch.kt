package io.github.hlgaukll.lazycontrol.remote

import android.app.KeyguardManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.PowerManager

internal class LockWatch(private val context: Context, private val changed: (Boolean) -> Unit) : BroadcastReceiver() {
    private val power = context.getSystemService(PowerManager::class.java)
    private val keyguard = context.getSystemService(KeyguardManager::class.java)

    val isLocked: Boolean get() = !power.isInteractive || keyguard.isKeyguardLocked

    fun start() {
        val filter = IntentFilter(Intent.ACTION_SCREEN_OFF)
        filter.addAction(Intent.ACTION_SCREEN_ON)
        filter.addAction(Intent.ACTION_USER_PRESENT)
        context.registerReceiver(this, filter)
    }

    fun stop() = context.unregisterReceiver(this)

    fun check() = changed(isLocked)

    override fun onReceive(context: Context, intent: Intent) = check()
}
