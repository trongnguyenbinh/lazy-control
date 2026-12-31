package io.github.hlgaukll.lazycontrol.link

data class MirrorRights(
    val getsNotices: Boolean = false,
    val repliesToNotices: Boolean = false,
    val showsNotices: Boolean = false,
    val controlsPlayer: Boolean = false
) {
    internal val all: List<Boolean> get() = listOf(getsNotices, repliesToNotices, showsNotices, controlsPlayer)
}
