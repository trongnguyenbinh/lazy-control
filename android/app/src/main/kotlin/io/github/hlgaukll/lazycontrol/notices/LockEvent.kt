package io.github.hlgaukll.lazycontrol.notices

internal data class LockFacts(val isInteractive: Boolean, val isKeyguardShown: Boolean, val isSecure: Boolean) {
    val isLocked: Boolean get() = !isInteractive || isKeyguardShown
}

internal enum class LockEvent {
    SCREEN_OFF, SCREEN_ON, USER_PRESENT, CHECK;

    fun isLockedAfter(wasLocked: Boolean, facts: LockFacts): Boolean = when (this) {
        SCREEN_OFF -> true
        SCREEN_ON -> if (facts.isSecure) wasLocked else facts.isLocked
        USER_PRESENT -> facts.isLocked
        CHECK -> wasLocked || facts.isLocked
    }
}
