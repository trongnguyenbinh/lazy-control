package io.github.hlgaukll.lazycontrol.look

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.os.Build

class PhotoPermission(private val context: Context) {
    fun current(): PhotoAccess = when {
        Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE -> PhotoAccess.of(
            hasImages = isGiven(Manifest.permission.READ_MEDIA_IMAGES),
            hasVideos = isGiven(Manifest.permission.READ_MEDIA_VIDEO),
            hasChosen = isGiven(Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED)
        )
        Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU -> PhotoAccess.of(
            hasImages = isGiven(Manifest.permission.READ_MEDIA_IMAGES),
            hasVideos = isGiven(Manifest.permission.READ_MEDIA_VIDEO),
            hasChosen = false
        )
        else -> isGiven(Manifest.permission.READ_EXTERNAL_STORAGE).let { PhotoAccess.of(it, it, hasChosen = false) }
    }

    private fun isGiven(permission: String) = context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED

    companion object {
        val asked: Array<String>
            get() = when {
                Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE -> arrayOf(
                    Manifest.permission.READ_MEDIA_IMAGES,
                    Manifest.permission.READ_MEDIA_VIDEO,
                    Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED
                )
                Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU ->
                    arrayOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VIDEO)
                else -> arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE)
            }

        fun missing(access: PhotoAccess, canShowNotice: Boolean): Array<String> {
            val photos = if (access == PhotoAccess.NONE) asked else emptyArray()
            val asksForNotices = !canShowNotice && Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU
            return if (asksForNotices) photos + Manifest.permission.POST_NOTIFICATIONS else photos
        }
    }
}
