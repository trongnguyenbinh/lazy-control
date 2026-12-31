package io.github.hlgaukll.lazycontrol.pages.notices

import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.storage.NoticeChoices
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn

class NoticesModel(scope: CoroutineScope, link: PhoneLink, private val mirror: Mirror, private val preferences: Preferences) : NoticesActions {
    val state: StateFlow<NoticesState> = combine(
        mirror.noticeViewer.view, mirror.pictures.view, preferences.choices, link.paired
    ) { pcs, pictures, choices, paired ->
        NoticesState(pcs, pictures, choices.notices, paired.any { it.mirror.showsNotices })
    }.stateIn(scope, SharingStarted.WhileSubscribed(), NoticesState())

    override fun dismiss(pcId: String, id: Int) = mirror.noticeViewer.dismiss(pcId, id)

    override fun wantPicture(pcId: String, name: PictureName) = mirror.pictures.want(pcId, name)

    override fun change(change: (NoticeChoices) -> NoticeChoices) = preferences.changeNotices(change)
}
