package io.github.hlgaukll.lazycontrol.steering

enum class SteeringAnswer { WAITING, MISSING, OFF, LOCKED, READY }

enum class SteeringNotice { REFUSED, TAKEN_BACK, TOO_LONG }

data class SteeringView(
    val answers: Map<String, SteeringAnswer> = emptyMap(),
    val controlledId: String? = null,
    val usedId: String? = null,
    val takesText: Boolean = false,
    val isBlocked: Boolean = false,
    val notice: SteeringNotice? = null,
    val latches: Map<KeyModifier, Latch> = emptyMap()
)
