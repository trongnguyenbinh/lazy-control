package io.github.hlgaukll.lazycontrol.pages.home

import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import io.github.hlgaukll.lazycontrol.playing.PlayerAction
import io.github.hlgaukll.lazycontrol.playing.PlayerView
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn

data class PlayerRow(val pcId: String, val view: PlayerView, val cover: SmallPicture?)

interface PlayersActions {
    fun act(pcId: String, action: PlayerAction, position: Int? = null)

    fun showAgain(pcId: String)

    fun wantPicture(pcId: String, name: PictureName)
}

class PlayersModel(scope: CoroutineScope, private val mirror: Mirror) : PlayersActions {
    val rows: StateFlow<List<PlayerRow>> = combine(mirror.playerViewer.view, mirror.pictures.view) { views, pictures ->
        views.map { (pcId, view) -> PlayerRow(pcId, view, pictures[pcId]?.get(view.state?.track?.cover)) }
    }.stateIn(scope, SharingStarted.WhileSubscribed(), emptyList())

    override fun act(pcId: String, action: PlayerAction, position: Int?) = mirror.playerViewer.act(pcId, action, position)

    override fun showAgain(pcId: String) = mirror.playerViewer.showAgain(pcId)

    override fun wantPicture(pcId: String, name: PictureName) = mirror.pictures.want(pcId, name)
}
