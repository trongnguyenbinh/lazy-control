package io.github.hlgaukll.lazycontrol.background

import io.github.hlgaukll.lazycontrol.connection.Work

data class Situation(
    val isVisible: Boolean = false,
    val isPreparing: Boolean = false,
    val isStayingConnected: Boolean = false,
    val work: Work = Work.NONE,
    val isControlled: Boolean = false,
    val isManaging: Boolean = false,
    val isLookedAt: Boolean = false,
    val isAnswering: Boolean = false
) {
    val needsLink: Boolean get() = isVisible || needsService
    val needsService: Boolean get() = isPreparing || isStayingConnected || work != Work.NONE || isControlled || isManaging || isLookedAt
    val keepsAwake: Boolean get() = work == Work.WORKING || isControlled || isManaging || isAnswering
}
