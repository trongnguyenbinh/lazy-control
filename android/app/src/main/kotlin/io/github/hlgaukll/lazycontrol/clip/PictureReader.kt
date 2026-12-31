package io.github.hlgaukll.lazycontrol.clip

import android.content.ContentResolver
import android.graphics.Bitmap
import android.graphics.ImageDecoder
import android.net.Uri
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import io.github.hlgaukll.lazycontrol.clipboard.ContentFault
import io.github.hlgaukll.lazycontrol.clipboard.PngHeader
import java.io.IOException

internal class PictureReader(private val resolver: ContentResolver) {
    private class TooLargeException : IOException("The picture has too many pixels.")

    fun read(address: Uri): ClipReading = try {
        if (isPng(address)) unchanged(address) else converted(address)
    } catch (_: TooLargeException) {
        tooLarge
    } catch (_: IOException) {
        ClipReading.Refused(NotSent.NOT_READ)
    } catch (_: RuntimeException) {
        ClipReading.Refused(NotSent.NOT_READ)
    } catch (_: OutOfMemoryError) {
        tooLarge
    }

    private fun isPng(address: Uri): Boolean {
        val header = open(address).use { input ->
            val start = ByteArray(HEADER)
            var filled = 0
            while (filled < HEADER) {
                val count = input.read(start, filled, HEADER - filled)
                if (count < 0) break
                filled += count
            }
            start.copyOf(filled)
        }
        val fault = PngHeader.faultOf(header)
        return fault == null || fault == ContentFault.TOO_LARGE
    }

    private fun unchanged(address: Uri): ClipReading = pictureOf(open(address).use { LimitedBytes.of(it, ClipboardContent.MAX_PICTURE) })

    private fun converted(address: Uri): ClipReading {
        val bitmap = ImageDecoder.decodeBitmap(ImageDecoder.createSource(resolver, address)) { decoder, info, _ ->
            if (!PngHeader.fits(info.size.width.toLong(), info.size.height.toLong())) throw TooLargeException()
            decoder.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
        }
        val target = LimitedBytes(ClipboardContent.MAX_PICTURE)
        try {
            if (!bitmap.compress(Bitmap.CompressFormat.PNG, BEST, target) && !target.isFull) return ClipReading.Refused(NotSent.NOT_READ)
        } finally {
            bitmap.recycle()
        }
        return pictureOf(target.bytes())
    }

    private fun pictureOf(png: ByteArray?) = if (png == null) tooLarge else ClipReading.of(ClipboardContent.Picture(png))

    private fun open(address: Uri) = resolver.openInputStream(address) ?: throw IOException("The picture cannot be opened.")

    private companion object {
        const val HEADER = 24
        const val BEST = 100
        val tooLarge = ClipReading.Refused(NotSent.PICTURE_TOO_LARGE)
    }
}
