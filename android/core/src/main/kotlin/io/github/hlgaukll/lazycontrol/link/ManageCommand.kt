package io.github.hlgaukll.lazycontrol.link

import kotlinx.serialization.json.put

data class ManageCommand(val request: Int, val action: String, val value: Int? = null) {
    init {
        require(request in REQUESTS && if (action == VOLUME) value in percent else value == null) { "The command is not valid." }
    }

    fun write(): ByteArray = writeJson {
        put("request", request)
        put("action", action)
        if (value != null) put("value", value)
    }

    fun refused(reason: ManageReason = ManageReason.NOT_ALLOWED): ManageReply = ManageReply(request, ManageResult.REFUSED, reason)

    companion object {
        internal val REQUESTS = 1..Int.MAX_VALUE
        private const val VOLUME = "volume"
        private val percent = 0..100

        fun read(content: ByteArray): ManageCommand {
            val fields = JsonFields.read(content)
            val action = fields.text("action")
            val value = if (action == VOLUME) fields.whole("value", percent) else null
            return ManageCommand(fields.whole("request", REQUESTS), action, value)
        }
    }
}
