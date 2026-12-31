package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.put

enum class PlayerPhase(internal val wireName: String, internal val hasTrack: Boolean) {
    PLAYING("playing", true),
    PAUSED("paused", true),
    NONE("none", false),
    OFF("off", false)
}

data class PlayingState(val phase: PlayerPhase, val track: PlayingTrack? = null) {
    init {
        require(phase.hasTrack == (track != null)) { "The state of the player is not valid." }
    }

    fun positionAfter(milliseconds: Long): Int? =
        if (phase == PlayerPhase.PLAYING) track?.positionAfter(milliseconds) else track?.position

    internal fun write(): ByteArray = writeJson {
        put("state", phase.wireName)
        track?.write(this)
    }

    internal companion object {
        fun read(content: ByteArray): PlayingState {
            val fields = JsonFields.read(content)
            val name = fields.text("state")
            val phase = PlayerPhase.entries.find { it.wireName == name } ?: PlayerPhase.NONE
            return PlayingState(phase, if (phase.hasTrack) PlayingTrack.read(fields) else null)
        }
    }
}
