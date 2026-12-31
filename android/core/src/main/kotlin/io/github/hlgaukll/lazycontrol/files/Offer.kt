package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.ShownName
import io.github.hlgaukll.lazycontrol.link.WireNamed
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.put

enum class OfferKind(override val wireName: String) : WireNamed {
    SEND("send"),
    COPY("copy"),
    DRAG("drag"),
    SHELF("shelf")
}

data class Offer(val id: String, val kind: OfferKind, val count: Int, val name: String, val again: Boolean) {
    init {
        require(OfferId.isValid(id) && count in COUNTS) { "The offer is not valid." }
    }

    fun write(): ByteArray = writeJson {
        put("id", id)
        put("kind", kind.wireName)
        put("count", count)
        put("name", ShownName.clean(name, MAX_NAME_LENGTH))
        put("again", again)
    }

    companion object {
        private const val MAX_NAME_LENGTH = 255
        private val COUNTS = 1..FileList.MAX_ITEMS

        fun read(content: ByteArray): Offer {
            val fields = JsonFields.read(content)
            return Offer(
                OfferId.read(fields, "id"),
                fields.named("kind", OfferKind.entries),
                fields.whole("count", COUNTS),
                ShownName.clean(fields.text("name"), MAX_NAME_LENGTH),
                fields.flag("again")
            )
        }
    }
}
