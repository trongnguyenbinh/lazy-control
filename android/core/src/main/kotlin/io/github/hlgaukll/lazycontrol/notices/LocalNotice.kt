package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.pictures.SmallPicture

class LocalNotice(
    val key: String,
    val app: String,
    val appId: String,
    val title: String?,
    val text: String?,
    val time: Long,
    val isSilent: Boolean,
    val alertsOnce: Boolean,
    val canReply: Boolean,
    val icon: SmallPicture?,
    val otherTexts: List<String> = emptyList()
)
