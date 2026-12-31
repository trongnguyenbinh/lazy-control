package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.WireNamed
import io.github.hlgaukll.lazycontrol.link.writeJson
import kotlinx.serialization.json.put

enum class OfferStatus(override val wireName: String) : WireNamed {
    ACCEPTED("accepted"),
    REFUSED("refused"),
    PAUSED("paused"),
    RUNNING("running"),
    DONE("done"),
    FAILED("failed"),
    CANCELLED("cancelled"),
    REPLACED("replaced"),
    GONE("gone")
}

data class OfferState(val id: String, val status: OfferStatus) {
    init {
        require(OfferId.isValid(id)) { "The identifier of the offer is not valid." }
    }

    fun write(): ByteArray = writeJson {
        put("id", id)
        put("state", status.wireName)
    }

    companion object {
        fun read(content: ByteArray): OfferState {
            val fields = JsonFields.read(content)
            return OfferState(OfferId.read(fields, "id"), fields.named("state", OfferStatus.entries))
        }
    }
}
