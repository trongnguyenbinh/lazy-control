package io.github.hlgaukll.lazycontrol.link

data class PcAddress(val host: String, val port: Int) {
    init {
        require(host.isNotBlank() && port in PORTS) { "The address is not valid." }
    }

    companion object {
        const val PREFERRED_PORT = 48610
        internal val PORTS = 1..65_535
        private const val BYTE = "(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])"
        private val TYPED = Regex("($BYTE(\\.$BYTE){3})(:([0-9]{1,5}))?")
        private const val HOST_GROUP = 1
        private const val PORT_GROUP = 6

        fun parse(typed: String): PcAddress? {
            val match = TYPED.matchEntire(typed.trim()) ?: return null
            val port = match.groups[PORT_GROUP]?.value?.toInt() ?: PREFERRED_PORT
            return if (port in PORTS) PcAddress(match.groupValues[HOST_GROUP], port) else null
        }
    }
}
