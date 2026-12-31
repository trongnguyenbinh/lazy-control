package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.ShownName
import io.github.hlgaukll.lazycontrol.link.refuse
import io.github.hlgaukll.lazycontrol.notices.NoticeText
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import kotlinx.serialization.json.JsonObjectBuilder
import kotlinx.serialization.json.add
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray

data class PlayingTrack(
    val app: String,
    val number: Int,
    val title: String?,
    val artist: String?,
    val position: Int?,
    val length: Int?,
    val speed: Int?,
    val can: Set<PlayerAction>,
    val cover: PictureName?
) {
    fun positionAfter(milliseconds: Long): Int? {
        val start = position ?: return null
        val now = start + milliseconds * (speed ?: NORMAL_SPEED) / NORMAL_SPEED
        return now.coerceIn(0, (length ?: Int.MAX_VALUE).toLong()).toInt()
    }

    internal fun write(target: JsonObjectBuilder) {
        target.put("app", app)
        target.put("track", number)
        if (title != null) target.put("title", title)
        if (artist != null) target.put("artist", artist)
        if (position != null) target.put("position", position)
        if (length != null) target.put("length", length)
        if (speed != null) target.put("speed", speed)
        target.putJsonArray("can") { can.sorted().forEach { add(it.wireName) } }
        if (cover != null) target.put("cover", cover.hex)
    }

    override fun toString() = "PlayingTrack"

    companion object {
        const val NORMAL_SPEED = 100
        internal val positions = 0..Int.MAX_VALUE
        internal val numbers = 1..Int.MAX_VALUE
        internal val speeds = 1..1_000
        private const val MAX_ACTIONS = 16
        private const val MAX_ACTION = 32

        internal fun read(fields: JsonFields): PlayingTrack = PlayingTrack(
            ShownName.clean(fields.text("app", 1..NoticeText.MAX_APP), NoticeText.MAX_APP),
            fields.whole("track", numbers),
            fields.textOrNull("title", 1..NoticeText.MAX_LINE)?.let(NoticeText::line),
            fields.textOrNull("artist", 1..NoticeText.MAX_LINE)?.let(NoticeText::line),
            fields.wholeOrNull("position", positions),
            fields.wholeOrNull("length", numbers),
            fields.wholeOrNull("speed", speeds),
            actions(fields.texts("can")),
            fields.textOrNull("cover")?.let { PictureName.read(it) }
        )

        private fun actions(names: List<String>): Set<PlayerAction> {
            if (names.size > MAX_ACTIONS || names.any { it.length > MAX_ACTION }) refuse("The list of actions is not valid.")
            return PlayerAction.entries.filter { it.wireName in names }.toSet()
        }
    }
}
