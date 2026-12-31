package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.refuse
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.put

internal class NoticeAct(val request: Int, val id: Int, val action: String, val text: String? = null) {
    init {
        require(request in Notice.ids && id in Notice.ids && (action == REPLY) == (text != null)) { "The action is not valid." }
    }

    fun write(): ByteArray = writeJson {
        put("request", request)
        put("id", id)
        put("action", action)
        if (text != null) put("text", text)
    }

    companion object {
        const val DISMISS = "dismiss"
        const val REPLY = "reply"

        fun read(content: ByteArray): NoticeAct {
            val fields = JsonFields.read(content)
            val action = fields.text("action")
            val text = if (action == REPLY) fields.text("text") else null
            if (text != null && !NoticeText.isReply(text)) refuse("The text of a reply is not valid.")
            return NoticeAct(fields.whole("request", Notice.ids), fields.whole("id", Notice.ids), action, text)
        }
    }
}
