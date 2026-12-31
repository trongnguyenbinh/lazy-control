package io.github.hlgaukll.lazycontrol.clip

import android.content.ClipData
import android.content.ClipDescription
import android.content.ClipboardManager
import android.content.Context
import android.os.PersistableBundle
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

class SystemClipboard(
    private val scope: CoroutineScope,
    private val context: Context,
    private val pictures: PictureShelf,
    private val isLocked: () -> Boolean
) : ClipPlace {
    private val manager = context.getSystemService(ClipboardManager::class.java)
    private var ending: Job? = null

    override fun set(pcId: String, content: ClipboardContent): Boolean {
        ending?.cancel()
        pictures.clear()
        val clip = clipOf(pcId, content)
        clip.description.extras = marks()
        return try {
            manager.setPrimaryClip(clip)
            true
        } catch (_: RuntimeException) {
            pictures.clear()
            false
        }
    }

    private fun clipOf(pcId: String, content: ClipboardContent): ClipData = when (content) {
        is ClipboardContent.Text -> ClipData.newPlainText("", content.text)
        is ClipboardContent.Picture -> {
            val address = PictureProvider.addressOf(context, pictures.put(pcId, content.png))
            ending = scope.launch {
                delay(PictureShelf.LIMIT)
                pictures.clearOld()
            }
            ClipData(ClipDescription("", arrayOf(PictureProvider.TYPE)), ClipData.Item(address))
        }
    }

    private fun marks() = PersistableBundle().apply {
        putBoolean(ClipMarks.FROM_PC, true)
        putBoolean(ClipMarks.FROM_OTHER_DEVICE, true)
        if (isLocked()) putBoolean(ClipMarks.SENSITIVE, true)
    }
}
