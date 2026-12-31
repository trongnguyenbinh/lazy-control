package io.github.hlgaukll.lazycontrol.storage

import java.io.IOException
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.intOrNull

internal class StoredObject private constructor(private val fields: Map<String, JsonElement>, val isMissing: Boolean) {
    operator fun get(name: String): JsonElement? = fields[name]

    companion object {
        fun read(file: SafeFile): StoredObject = try {
            val text = file.read()
            val fields = if (text == null) null else Json.parseToJsonElement(text) as? JsonObject
            StoredObject(fields.orEmpty(), text == null)
        } catch (_: IOException) {
            StoredObject(emptyMap(), false)
        } catch (_: SerializationException) {
            StoredObject(emptyMap(), false)
        }
    }
}

internal fun JsonElement?.asText(): String? = (this as? JsonPrimitive)?.takeIf { it.isString }?.contentOrNull

internal fun JsonElement?.asFlag(): Boolean? = (this as? JsonPrimitive)?.takeIf { !it.isString }?.booleanOrNull

internal fun JsonElement?.asWhole(): Int? = (this as? JsonPrimitive)?.takeIf { !it.isString }?.intOrNull
