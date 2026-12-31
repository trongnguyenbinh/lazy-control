package io.github.hlgaukll.lazycontrol.notices

import android.content.pm.PackageManager
import android.util.LruCache
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture

class AppFacts(private val packages: PackageManager) {
    private class Icon(val picture: SmallPicture?)

    private val icons = LruCache<String, Icon>(MAX_ICONS)

    fun nameOf(appId: String): String = try {
        packages.getApplicationLabel(packages.getApplicationInfo(appId, 0)).toString().ifBlank { appId }
    } catch (_: PackageManager.NameNotFoundException) {
        appId
    }

    fun iconOf(appId: String): SmallPicture? = (icons[appId] ?: Icon(read(appId)).also { icons.put(appId, it) }).picture

    private fun read(appId: String): SmallPicture? = try {
        pictureOf(packages.getApplicationIcon(appId))
    } catch (_: PackageManager.NameNotFoundException) {
        null
    }

    private companion object {
        const val MAX_ICONS = 64
    }
}
