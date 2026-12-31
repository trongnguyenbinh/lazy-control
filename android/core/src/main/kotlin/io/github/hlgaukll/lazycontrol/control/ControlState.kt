package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.WireNamed
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.put

enum class Readiness(override val wireName: String) : WireNamed {
    OFF("off"), LOCKED("locked"), READY("ready")
}

data class ControlState(val readiness: Readiness, val typing: Boolean) {
    fun write(): ByteArray = writeJson {
        put("state", readiness.wireName)
        put("typing", typing)
    }

    companion object {
        fun read(content: ByteArray): ControlState {
            val fields = JsonFields.read(content)
            val state = fields.text("state")
            return ControlState(Readiness.entries.find { it.wireName == state } ?: Readiness.OFF, fields.flag("typing"))
        }
    }
}
