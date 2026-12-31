package io.github.hlgaukll.lazycontrol.share

import android.content.ClipData
import android.content.Intent
import android.net.Uri
import androidx.core.content.IntentCompat
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent

class SharedContent private constructor(
    val addresses: List<Uri>, val refused: Int, val isWithheld: Boolean = false, val text: ClipboardContent.Text? = null
) {
    companion object {
        fun withheld() = SharedContent(emptyList(), 0, isWithheld = true)

        fun read(intent: Intent, check: ShareCheck): SharedContent {
            val text = textOf(intent)
            val given = given(intent, text != null).distinct()
            val accepted = given.filter { check.accepts(it.scheme, it.authority) }
            return SharedContent(accepted, given.size - accepted.size, text = text.takeIf { given.isEmpty() })
        }

        private fun textOf(intent: Intent): ClipboardContent.Text? = try {
            val text = if (intent.action == Intent.ACTION_SEND) intent.getCharSequenceExtra(Intent.EXTRA_TEXT) else null
            text?.toString()?.takeIf { it.isNotEmpty() }?.let { ClipboardContent.Text(it) }
        } catch (_: RuntimeException) {
            null
        }

        private fun given(intent: Intent, hasText: Boolean): List<Uri> = try {
            sharedFiles(streamsOf(intent), hasText) { addressesOf(intent.clipData) }
        } catch (_: RuntimeException) {
            emptyList()
        }

        private fun streamsOf(intent: Intent): List<Uri> = when (intent.action) {
            Intent.ACTION_SEND -> listOfNotNull(IntentCompat.getParcelableExtra(intent, Intent.EXTRA_STREAM, Uri::class.java))
            Intent.ACTION_SEND_MULTIPLE ->
                IntentCompat.getParcelableArrayListExtra(intent, Intent.EXTRA_STREAM, Uri::class.java).orEmpty().filterIsInstance<Uri>()
            else -> emptyList()
        }

        private fun addressesOf(clip: ClipData?): List<Uri> =
            if (clip == null) emptyList() else (0 until clip.itemCount).mapNotNull { clip.getItemAt(it).uri }
    }
}
