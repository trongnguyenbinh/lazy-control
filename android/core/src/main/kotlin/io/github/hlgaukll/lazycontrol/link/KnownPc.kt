package io.github.hlgaukll.lazycontrol.link

data class KnownPc(
    val id: String,
    val name: String,
    val addresses: List<PcAddress> = emptyList(),
    val getsFiles: Boolean = false,
    val sendsFiles: Boolean = false,
    val kind: DeviceKind = DeviceKind.PC,
    val controls: Boolean = false,
    val getsClipboard: Boolean = false,
    val sendsClipboard: Boolean = false,
    val managesPhone: Boolean = false,
    val mirror: MirrorRights = MirrorRights(),
    val content: ContentRights = ContentRights()
) {
    private val rights: List<Boolean>
        get() = listOf(getsFiles, sendsFiles, controls, getsClipboard, sendsClipboard, managesPhone) + mirror.all + content.all

    init {
        require(DeviceId.isValid(id)) { "The identifier is not valid." }
    }

    fun reachedAt(address: PcAddress): KnownPc = copy(addresses = (listOf(address) + (addresses - address)).take(MAX_ADDRESSES))

    fun seenAs(hello: Hello): KnownPc =
        copy(name = ShownName.clean(hello.name, ShownName.MAX_DEVICE_LENGTH), kind = hello.kind)

    fun hasMoreRightsThan(other: KnownPc): Boolean = rights.zip(other.rights).any { (now, before) -> now && !before }

    private companion object {
        const val MAX_ADDRESSES = 4
    }
}
