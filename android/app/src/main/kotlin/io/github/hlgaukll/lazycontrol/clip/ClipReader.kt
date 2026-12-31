package io.github.hlgaukll.lazycontrol.clip

import android.content.ClipData
import android.content.ClipDescription
import android.content.ClipboardManager
import android.content.Context
import android.net.Uri
import android.text.Html
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import io.github.hlgaukll.lazycontrol.share.ShareCheck
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

class ClipReader(context: Context, private val check: () -> ShareCheck) : ClipSource {
    private val resolver = context.contentResolver
    private val manager = context.getSystemService(ClipboardManager::class.java)
    private val pictures = PictureReader(resolver)

    override suspend fun read(): ClipReading {
        val item = try {
            val description = manager.primaryClipDescription ?: return nothing
            refusalOf(description)?.let { return it }
            val clip = manager.primaryClip?.takeIf { it.itemCount > 0 } ?: return nothing
            refusalOf(clip.description)?.let { return it }
            clip.getItemAt(0)
        } catch (_: RuntimeException) {
            return ClipReading.Refused(NotSent.NOT_READ)
        }
        return withContext(Dispatchers.IO) { read(item) }
    }

    private fun refusalOf(description: ClipDescription): ClipReading.Refused? {
        val marks = description.extras ?: return null
        return ClipMarks.refusalOf { marks.getBoolean(it, false) }?.let { ClipReading.Refused(it) }
    }

    private fun read(item: ClipData.Item): ClipReading {
        val text = item.text?.toString().orEmpty().ifEmpty { plain(item.htmlText) }
        if (text.isNotEmpty()) return ClipReading.of(ClipboardContent.Text(text))
        val address = item.uri ?: return nothing
        return if (isPicture(address)) pictures.read(address) else ClipReading.Refused(NotSent.FILES)
    }

    private fun plain(html: String?): String = if (html == null) "" else Html.fromHtml(html, Html.FROM_HTML_MODE_COMPACT).toString().trim()

    private fun isPicture(address: Uri): Boolean = try {
        check().accepts(address.scheme, address.authority) && resolver.getType(address)?.startsWith(PICTURES) == true
    } catch (_: RuntimeException) {
        false
    }

    private companion object {
        const val PICTURES = "image/"
        val nothing = ClipReading.Refused(NotSent.NOTHING)
    }
}
