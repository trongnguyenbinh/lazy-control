package io.github.hlgaukll.lazycontrol.pages.notices

import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture

@Composable
internal fun WantPicture(name: PictureName?, picture: SmallPicture?, want: (PictureName) -> Unit) = LaunchedEffect(name, picture == null) {
    if (name != null && picture == null) want(name)
}
