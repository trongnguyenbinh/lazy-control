package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.refuse
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.put

data class ItemsPage(val request: UInt, val items: List<FileItem>, val more: Boolean) {
    init {
        require(items.isNotEmpty() || !more) { "A page before others needs an item." }
    }

    fun write(): ByteArray = writeJson {
        put("request", request.toLong())
        put("items", JsonArray(items.map(FileItem::toJson)))
        put("more", more)
    }

    companion object {
        const val MAX_SIZE = 262_144

        fun read(content: ByteArray): ItemsPage {
            val fields = JsonFields.read(content)
            val items = fields.objects("items").map(FileItem::read)
            val more = fields.flag("more")
            if (items.isEmpty() && more) refuse("A page before others has no item.")
            return ItemsPage(fields.request("request"), items, more)
        }
    }
}
