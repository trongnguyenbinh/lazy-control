package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.WireNamed
import io.github.hlgaukll.lazycontrol.link.refuse
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray

enum class AreaState(override val wireName: String) : WireNamed {
    OFF("off"), NONE("none"), MISSING("missing"), LOCKED("locked"), SOME("some"), READY("ready");

    internal val isOpen: Boolean get() = this == LOCKED || this == SOME || this == READY
}

internal object ContentState {
    private const val MAX_ACTIONS = 16

    fun of(photos: AreaState): Message = Message(
        MessageType.CONTENT_STATE,
        writeJson {
            put("photos", photos.wireName)
            put("place", false)
            putJsonArray("can") { }
        }
    )

    fun check(content: ByteArray) {
        val fields = JsonFields.read(content)
        fields.textOrNull("photos")
        if (fields.has("place")) fields.flag("place")
        val actions = if (fields.has("can")) fields.texts("can") else emptyList()
        if (actions.size > MAX_ACTIONS || actions.any { it.length !in ContentRequest.names }) refuse("The list of actions is not valid.")
    }
}
