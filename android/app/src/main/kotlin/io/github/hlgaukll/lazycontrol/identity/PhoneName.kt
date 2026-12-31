package io.github.hlgaukll.lazycontrol.identity

import android.content.ContentResolver
import android.os.Build
import android.provider.Settings

class PhoneName(private val resolver: ContentResolver) {
    fun current(): String = Settings.Global.getString(resolver, Settings.Global.DEVICE_NAME)?.ifBlank { null } ?: Build.MODEL
}
