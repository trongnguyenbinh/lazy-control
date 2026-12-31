package io.github.hlgaukll.lazycontrol.pages

import android.app.NotificationManager
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.provider.Settings
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.lifecycle.compose.LifecycleResumeEffect

internal fun openSettings(context: Context, vararg pages: Intent): Boolean {
    for (page in pages) {
        try {
            context.startActivity(page)
            return true
        } catch (_: ActivityNotFoundException) {
            continue
        }
    }
    return false
}

internal fun openNotices(context: Context) =
    openSettings(context, Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, context.packageName))

@Composable
internal fun areNoticesOff(context: Context): Boolean {
    var areOff by remember { mutableStateOf(false) }
    LifecycleResumeEffect(context) {
        areOff = !context.getSystemService(NotificationManager::class.java).areNotificationsEnabled()
        onPauseOrDispose { }
    }
    return areOff
}
