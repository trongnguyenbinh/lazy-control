package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.put

internal data class PlayerCommand(val action: PlayerAction?, val track: Int? = null, val position: Int? = null) {
    init {
        require((action == PlayerAction.SEEK) == (track != null) && (track != null) == (position != null)) { "The command is not valid." }
    }

    fun write(): ByteArray = writeJson {
        put("action", requireNotNull(action).wireName)
        if (track != null) put("track", track)
        if (position != null) put("position", position)
    }

    companion object {
        fun read(content: ByteArray): PlayerCommand {
            val fields = JsonFields.read(content)
            val name = fields.text("action")
            val action = PlayerAction.entries.find { it.wireName == name }
            if (action != PlayerAction.SEEK) return PlayerCommand(action)
            return PlayerCommand(action, fields.whole("track", PlayingTrack.numbers), fields.whole("position", PlayingTrack.positions))
        }
    }
}
