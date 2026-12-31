package io.github.hlgaukll.lazycontrol.pages.notices

import androidx.annotation.DrawableRes
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.size
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.notices.bitmapOf
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture

@Composable
internal fun PictureOrIcon(picture: SmallPicture?, @DrawableRes icon: Int, side: Dp = 24.dp) {
    val bitmap = remember(picture) { picture?.let(::bitmapOf)?.asImageBitmap() }
    if (bitmap == null) {
        Icon(painterResource(icon), contentDescription = null, modifier = Modifier.size(side), tint = MaterialTheme.colorScheme.secondary)
    } else {
        Image(bitmap, contentDescription = null, modifier = Modifier.size(side))
    }
}
