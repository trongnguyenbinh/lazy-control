package io.github.hlgaukll.lazycontrol.link

data class ContentRights(val seesPhotos: Boolean = false, val whileLocked: Boolean = false, val isStopped: Boolean = false) {
    internal val all: List<Boolean> get() = listOf(seesPhotos, whileLocked, !isStopped)
}
