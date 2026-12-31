package io.github.hlgaukll.lazycontrol.link

import kotlinx.serialization.json.put

enum class ManageResult(override val wireName: String, internal val hasReason: Boolean) : WireNamed {
    ACCEPTED("accepted", false),
    ENDING("ending", false),
    REFUSED("refused", true),
    FAILED("failed", true),
    CANCELLED("cancelled", false)
}

enum class ManageReason(override val wireName: String) : WireNamed {
    NOT_ALLOWED("notAllowed"),
    BUSY("busy"),
    UNAVAILABLE("unavailable"),
    LOCKED("locked"),
    STOPPED("stopped"),
    ERROR("error")
}

data class ManageReply(val request: Int, val result: ManageResult, val reason: ManageReason? = null) {
    init {
        require(request in ManageCommand.REQUESTS && result.hasReason == (reason != null)) { "The reply is not valid." }
    }

    fun write(): ByteArray = writeJson {
        put("request", request)
        put("result", result.wireName)
        if (reason != null) put("reason", reason.wireName)
    }

    companion object {
        fun read(content: ByteArray): ManageReply {
            val fields = JsonFields.read(content)
            val result = fields.named("result", ManageResult.entries)
            if (fields.has("reason") != result.hasReason) refuse("The reason does not belong to the result.")
            val reason = if (result.hasReason) fields.named("reason", ManageReason.entries) else null
            return ManageReply(fields.whole("request", ManageCommand.REQUESTS), result, reason)
        }
    }
}
