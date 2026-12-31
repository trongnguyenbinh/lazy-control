package io.github.hlgaukll.lazycontrol.link

import kotlinx.serialization.json.put

data class Announcement(val version: Int, val id: String, val name: String, val port: Int, val kind: DeviceKind) {
    fun write(): ByteArray = writeJson {
        put("app", APP)
        put("version", version)
        put("id", id)
        put("name", ShownName.clean(name, ShownName.MAX_DEVICE_LENGTH))
        put("port", port)
        put("kind", kind.wireName)
    }

    companion object {
        const val MAX_SIZE = 512
        private const val APP = "lazy-control"

        fun read(datagram: ByteArray): Announcement? {
            if (datagram.size > MAX_SIZE) return null
            return try {
                readFields(JsonFields.read(datagram))
            } catch (_: InvalidContentException) {
                null
            }
        }

        private fun readFields(fields: JsonFields): Announcement? {
            val id = fields.text("id")
            if (fields.text("app") != APP || !DeviceId.isValid(id)) return null
            val version = fields.whole("version", Hello.OLDEST_VERSION..Int.MAX_VALUE)
            val name = ShownName.clean(fields.text("name"), ShownName.MAX_DEVICE_LENGTH)
            return Announcement(version, id, name, fields.whole("port", PcAddress.PORTS), DeviceKind.read(fields, "kind"))
        }
    }
}
