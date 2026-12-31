package io.github.hlgaukll.lazycontrol.link

enum class Purpose(override val wireName: String) : WireNamed {
    PAIR("pair"),
    SESSION("session"),
    DATA("data"),
    FILES("files"),
    CONTENT("content")
}
