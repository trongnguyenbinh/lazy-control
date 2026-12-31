package io.github.hlgaukll.lazycontrol.playing

data class PlayerView(
    val pcName: String,
    val state: PlayingState?,
    val receivedAt: Long = 0,
    val endedAt: Long? = null,
    val isStopped: Boolean = false
) {
    val isCurrent: Boolean get() = endedAt == null
    val actions: Set<PlayerAction> get() = state?.track?.can.orEmpty().takeIf { isCurrent }.orEmpty()

    fun positionAt(now: Long): Int? = state?.positionAfter((endedAt ?: now) - receivedAt)
}
