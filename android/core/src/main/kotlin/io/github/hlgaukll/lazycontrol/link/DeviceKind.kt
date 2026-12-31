package io.github.hlgaukll.lazycontrol.link

enum class DeviceKind(override val wireName: String) : WireNamed {
    PC("pc"),
    PHONE("phone");

    internal companion object {
        fun read(fields: JsonFields, name: String): DeviceKind = fields.namedOrNull(name, entries) ?: PC
    }
}
