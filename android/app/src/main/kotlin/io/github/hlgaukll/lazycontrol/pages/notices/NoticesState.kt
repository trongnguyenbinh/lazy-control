package io.github.hlgaukll.lazycontrol.pages.notices

import io.github.hlgaukll.lazycontrol.notices.PcNotices
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import io.github.hlgaukll.lazycontrol.storage.NoticeChoices

data class NoticesState(
    val pcs: Map<String, PcNotices> = emptyMap(),
    val pictures: Map<String, Map<PictureName, SmallPicture>> = emptyMap(),
    val choices: NoticeChoices = NoticeChoices(),
    val isShowingAny: Boolean = false
)

interface NoticesActions {
    fun dismiss(pcId: String, id: Int)

    fun wantPicture(pcId: String, name: PictureName)

    fun change(change: (NoticeChoices) -> NoticeChoices)
}
