package io.github.hlgaukll.lazycontrol.playing

fun interface PlayerActor {
    fun act(action: PlayerAction, position: Int?)
}
