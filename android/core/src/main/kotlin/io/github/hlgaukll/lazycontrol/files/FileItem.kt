package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.JsonFields
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

data class FileItem(val path: String, val size: Long?, val modified: Long, val zone: Int? = null) {
    init {
        require((size == null || size in SIZES) && modified in TIMES && (zone == null || zone in ZONES)) { "The item is not valid." }
    }

    val isFolder: Boolean get() = size == null

    fun holds(position: Long, length: Int): Boolean =
        size != null && position >= 0 && length in ReadRequest.LENGTHS && position <= size - length

    internal fun toJson(): JsonObject = buildJsonObject {
        put("path", path)
        if (size != null) put("size", size)
        put("modified", modified)
        if (zone != null) put("zone", zone)
    }

    companion object {
        private val SIZES = 0..Long.MAX_VALUE
        private val TIMES = 0..253_402_300_799_999
        private val ZONES = 3..4

        internal fun read(fields: JsonFields) = FileItem(
            fields.text("path"),
            if (fields.has("size")) fields.whole("size", SIZES) else null,
            fields.whole("modified", TIMES),
            fields.wholeOrNull("zone", ZONES)
        )
    }
}
