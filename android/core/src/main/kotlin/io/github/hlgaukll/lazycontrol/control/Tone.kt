package io.github.hlgaukll.lazycontrol.control

internal enum class Tone(val key: Char, val combining: String) {
    NONE('z', ""), ACUTE('s', "\u0301"), GRAVE('f', "\u0300"), HOOK('r', "\u0309"), TILDE('x', "\u0303"), DOT('j', "\u0323")
}
