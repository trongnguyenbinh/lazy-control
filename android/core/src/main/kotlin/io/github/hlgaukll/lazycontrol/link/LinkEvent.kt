package io.github.hlgaukll.lazycontrol.link

sealed interface LinkEvent {
    data class PairAgain(val id: String, val name: String) : LinkEvent

    data class PairingEnded(val result: PairingResult, val name: String) : LinkEvent

    data class Failed(val error: String) : LinkEvent
}
