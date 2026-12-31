package io.github.hlgaukll.lazycontrol.link

import kotlinx.serialization.json.put

data class Hello(val version: Int, val name: String, val purpose: Purpose, val session: String, val kind: DeviceKind, val look: Int? = null) {
    init {
        require(version >= OLDEST_VERSION && isSession(purpose, session)) { "The hello message is not valid." }
        require(if (purpose == Purpose.CONTENT) look in looks else look == null) { "The number of the look is not valid." }
    }

    val commonVersion: Int get() = minOf(version, CURRENT_VERSION)
    val hasFiles: Boolean get() = commonVersion >= FILES_VERSION
    val hasManaging: Boolean get() = commonVersion >= MANAGE_VERSION
    val hasControl: Boolean get() = commonVersion >= CONTROL_VERSION && kind == DeviceKind.PC
    val hasClipboard: Boolean get() = hasControl
    val hasPhoneState: Boolean get() = hasControl
    val hasMirror: Boolean get() = hasControl
    val hasContent: Boolean get() = hasControl

    fun write(): ByteArray = writeJson {
        put("version", version)
        put("name", ShownName.clean(name, ShownName.MAX_DEVICE_LENGTH))
        put("purpose", purpose.wireName)
        put("session", session)
        put("kind", kind.wireName)
        if (look != null) put("look", look)
    }

    companion object {
        const val CURRENT_VERSION = 4
        internal const val OLDEST_VERSION = 1
        private const val FILES_VERSION = 2
        private const val MANAGE_VERSION = 3
        private const val CONTROL_VERSION = 4
        private const val SESSION_LENGTH = 32
        private val looks = 1..Int.MAX_VALUE

        fun read(content: ByteArray): Hello {
            val fields = JsonFields.read(content)
            val version = fields.whole("version", OLDEST_VERSION..Int.MAX_VALUE)
            val name = ShownName.clean(fields.text("name"), ShownName.MAX_DEVICE_LENGTH)
            val purpose = fields.named("purpose", Purpose.entries)
            val session = fields.text("session")
            if (!isSession(purpose, session)) refuse("The session of the hello message is not valid.")
            val look = if (purpose == Purpose.CONTENT) fields.whole("look", looks) else null
            return Hello(version, name, purpose, session, DeviceKind.read(fields, "kind"), look)
        }

        private fun isSession(purpose: Purpose, session: String) =
            if (purpose == Purpose.PAIR) session.isEmpty() else Hex.isLowerCase(session, SESSION_LENGTH)
    }
}
