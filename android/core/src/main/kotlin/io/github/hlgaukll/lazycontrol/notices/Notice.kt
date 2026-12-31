package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.ShownName
import io.github.hlgaukll.lazycontrol.link.writeJson
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import kotlinx.serialization.json.put

data class Notice(
    val id: Int,
    val app: String,
    val appId: String,
    val title: String?,
    val text: String?,
    val time: Long,
    val isQuiet: Boolean,
    val canReply: Boolean,
    val icon: PictureName?
) {
    init {
        require(
            id in ids && app.length in 1..NoticeText.MAX_APP && appId.length in 1..NoticeText.MAX_APP_ID && time in times &&
                (title == null || title.length in 1..NoticeText.MAX_LINE) && (text == null || text.length in 1..NoticeText.MAX_TEXT)
        ) { "The notification is not valid." }
    }

    internal fun write(): ByteArray = writeJson {
        put("id", id)
        put("app", app)
        put("appId", appId)
        if (title != null) put("title", title)
        if (text != null) put("text", text)
        put("time", time)
        put("quiet", isQuiet)
        put("reply", canReply)
        if (icon != null) put("icon", icon.hex)
    }

    override fun toString() = "Notice"

    companion object {
        internal val ids = 1..Int.MAX_VALUE
        internal val times = 0L..253_402_300_799_999L

        internal fun read(content: ByteArray): Notice {
            val fields = JsonFields.read(content)
            return Notice(
                fields.whole("id", ids),
                ShownName.clean(fields.text("app", 1..NoticeText.MAX_APP), NoticeText.MAX_APP),
                fields.text("appId", 1..NoticeText.MAX_APP_ID),
                fields.textOrNull("title", 1..NoticeText.MAX_LINE)?.let(NoticeText::line),
                fields.textOrNull("text", 1..NoticeText.MAX_TEXT)?.let(NoticeText::lines),
                fields.whole("time", times),
                fields.flag("quiet"),
                fields.flag("reply"),
                fields.textOrNull("icon")?.let { PictureName.read(it) }
            )
        }
    }
}
