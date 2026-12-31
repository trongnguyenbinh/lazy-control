package io.github.hlgaukll.lazycontrol.pages.control

import io.github.hlgaukll.lazycontrol.connection.PairedPc

enum class ControlStatus { NOT_ALLOWED, SERVICE_OFF, STOPPED, OFFLINE, PC_TOO_OLD, READY }

data class ControlState(
    val pcs: List<PairedPc> = emptyList(),
    val isServiceOn: Boolean = false,
    val isStopped: Boolean = false,
    val isStayingConnected: Boolean = false,
    val isTelexOn: Boolean = false
) {
    fun statusOf(pc: PairedPc): ControlStatus = when {
        !pc.controls -> ControlStatus.NOT_ALLOWED
        !isServiceOn -> ControlStatus.SERVICE_OFF
        isStopped -> ControlStatus.STOPPED
        !pc.isConnected -> ControlStatus.OFFLINE
        pc.isTooOldForControl -> ControlStatus.PC_TOO_OLD
        else -> ControlStatus.READY
    }
}

interface ControlActions {
    fun allowControl(pcId: String, isAllowed: Boolean)

    fun allowAgain()

    fun setStayingConnected(isOn: Boolean)

    fun setTelex(isOn: Boolean)

    fun noticesRefused()
}
