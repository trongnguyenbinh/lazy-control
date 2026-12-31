package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.WireNamed

enum class PlayerAction(override val wireName: String) : WireNamed {
    PLAY("play"),
    PAUSE("pause"),
    NEXT("next"),
    PREVIOUS("previous"),
    SEEK("seek")
}
