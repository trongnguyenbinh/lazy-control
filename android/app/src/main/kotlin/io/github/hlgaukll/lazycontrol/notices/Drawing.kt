package io.github.hlgaukll.lazycontrol.notices

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Rect
import android.graphics.drawable.Drawable
import androidx.core.graphics.createBitmap
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import java.io.ByteArrayOutputStream

private const val ICON_SIDE = 96
private const val FULL_QUALITY = 100

internal fun pictureOf(drawable: Drawable): SmallPicture? {
    val bitmap = createBitmap(ICON_SIDE, ICON_SIDE)
    drawable.setBounds(0, 0, ICON_SIDE, ICON_SIDE)
    drawable.draw(Canvas(bitmap))
    return pictureOf(bitmap)
}

internal fun coverOf(bitmap: Bitmap): SmallPicture? =
    listOf(SmallPicture.MAX_SIDE, SmallPicture.MAX_SIDE / 2).firstNotNullOfOrNull { pictureOf(shrunk(bitmap, it)) }

internal fun bitmapOf(picture: SmallPicture): Bitmap? = BitmapFactory.decodeByteArray(picture.png, 0, picture.png.size)

private fun shrunk(bitmap: Bitmap, side: Int): Bitmap {
    val (width, height) = fittingSize(bitmap.width, bitmap.height, side)
    val small = createBitmap(width, height)
    val readable = if (bitmap.config == Bitmap.Config.HARDWARE) bitmap.copy(Bitmap.Config.ARGB_8888, false) else bitmap
    Canvas(small).drawBitmap(readable, null, Rect(0, 0, width, height), Paint(Paint.FILTER_BITMAP_FLAG))
    return small
}

internal fun fittingSize(width: Int, height: Int, side: Int): Pair<Int, Int> {
    val longest = maxOf(width, height)
    if (longest <= side) return width to height
    fun fit(length: Int) = (length.toLong() * side / longest).toInt().coerceAtLeast(1)
    return fit(width) to fit(height)
}

private fun pictureOf(bitmap: Bitmap): SmallPicture? {
    val png = ByteArrayOutputStream()
    return if (bitmap.compress(Bitmap.CompressFormat.PNG, FULL_QUALITY, png)) SmallPicture.of(png.toByteArray()) else null
}
