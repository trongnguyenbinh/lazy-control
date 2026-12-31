package io.github.hlgaukll.lazycontrol.notices

enum class ActProblem { NOT_ALLOWED, NOT_POSSIBLE, NOT_CONFIRMED }

data class ShownNotice(val notice: Notice, val isAnnounced: Boolean, val problem: ActProblem? = null)

data class PcNotices(val pcName: String, val isCurrent: Boolean, val isStopped: Boolean, val notices: List<ShownNotice>)
