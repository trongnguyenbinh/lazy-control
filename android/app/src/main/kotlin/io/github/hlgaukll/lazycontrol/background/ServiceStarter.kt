package io.github.hlgaukll.lazycontrol.background

import android.content.ClipData
import android.content.Context
import android.content.Intent
import android.net.Uri

class ServiceStarter(private val context: Context) {
    fun start(granted: List<Uri> = emptyList(), isFolder: Boolean = false) {
        if (granted.isEmpty()) return start(Intent(context, LinkService::class.java))
        for (part in granted.chunked(MAX_ADDRESSES)) {
            val clip = ClipData.newRawUri(null, part.first())
            part.drop(1).forEach { clip.addItem(ClipData.Item(it)) }
            val intent = Intent(context, LinkService::class.java).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            if (isFolder) intent.addFlags(Intent.FLAG_GRANT_PREFIX_URI_PERMISSION)
            intent.clipData = clip
            start(intent)
        }
    }

    private fun start(intent: Intent) {
        try {
            context.startForegroundService(intent)
        } catch (_: IllegalStateException) {
            return
        } catch (_: SecurityException) {
            return
        }
    }

    private companion object {
        const val MAX_ADDRESSES = 500
    }
}
