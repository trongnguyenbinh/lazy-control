package io.github.hlgaukll.lazycontrol.link

data class ConnectedPc(val id: String, val name: String, val kind: DeviceKind, val version: Int, val hasFilesOn: Boolean) {
    val needsUpdate: Boolean get() = version < Hello.CURRENT_VERSION
    val isNewer: Boolean get() = version > Hello.CURRENT_VERSION
}
