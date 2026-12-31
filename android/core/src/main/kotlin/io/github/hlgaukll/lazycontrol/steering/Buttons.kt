package io.github.hlgaukll.lazycontrol.steering

enum class MouseButton(internal val bit: Int) { LEFT(0x01), RIGHT(0x02), MIDDLE(0x04) }

enum class KeyModifier(internal val bit: Int) { CTRL(0x01), SHIFT(0x02), ALT(0x04), WINDOWS(0x08) }

enum class Latch { ONCE, STAYS }

enum class PcKey(internal val usage: Int) {
    B(0x05), C(0x06), V(0x19), Z(0x1D),
    ENTER(0x28), ESCAPE(0x29), BACKSPACE(0x2A), TAB(0x2B),
    F1(0x3A), F2(0x3B), F3(0x3C), F4(0x3D), F5(0x3E), F6(0x3F), F7(0x40), F8(0x41), F9(0x42), F10(0x43), F11(0x44), F12(0x45),
    HOME(0x4A), PAGE_UP(0x4B), DELETE(0x4C), END(0x4D), PAGE_DOWN(0x4E), RIGHT(0x4F), LEFT(0x50), DOWN(0x51), UP(0x52)
}

enum class MediaKey(internal val usage: Int) {
    PLAY_OR_PAUSE(0xCD), NEXT(0xB5), PREVIOUS(0xB6), MUTE(0xE2), LOUDER(0xE9), QUIETER(0xEA)
}

enum class Shortcut(internal val modifier: KeyModifier, internal val key: PcKey?) {
    COPY(KeyModifier.CTRL, PcKey.C),
    PASTE(KeyModifier.CTRL, PcKey.V),
    UNDO(KeyModifier.CTRL, PcKey.Z),
    START_MENU(KeyModifier.WINDOWS, null),
    START_GOOGLE_SLIDES(KeyModifier.CTRL, PcKey.F5)
}
