package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.put

data class ListRequest(val request: UInt, val id: String, val from: Int) {
    init {
        require(OfferId.isValid(id) && from in STARTS) { "The request for a list is not valid." }
    }

    fun write(): ByteArray = writeJson {
        put("request", request.toLong())
        put("id", id)
        put("from", from)
    }

    companion object {
        private val STARTS = 0..FileList.MAX_ITEMS

        fun read(content: ByteArray): ListRequest {
            val fields = JsonFields.read(content)
            return ListRequest(fields.request("request"), OfferId.read(fields, "id"), fields.whole("from", STARTS))
        }
    }
}
