package io.github.hlgaukll.lazycontrol.link

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonObjectBuilder
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.buildJsonObject

internal interface WireNamed {
    val wireName: String
}

internal fun writeJson(build: JsonObjectBuilder.() -> Unit): ByteArray = buildJsonObject(build).toString().encodeToByteArray()

internal class JsonFields private constructor(private val fields: JsonObject) {
    fun has(name: String): Boolean = name in fields

    fun text(name: String): String = textOf(value(name))

    fun text(name: String, lengths: IntRange): String = text(name).also { if (it.length !in lengths) refuse("A text has a length that is not allowed.") }

    fun textOrNull(name: String, lengths: IntRange = 0..Int.MAX_VALUE): String? = if (has(name)) text(name, lengths) else null

    fun flag(name: String): Boolean = when (literal(name)) {
        "true" -> true
        "false" -> false
        else -> refuse("A field is neither true nor false.")
    }

    fun whole(name: String, range: LongRange): Long = wholeOf(value(name), range)

    fun whole(name: String, range: IntRange): Int = whole(name, range.first.toLong()..range.last.toLong()).toInt()

    fun wholeOrNull(name: String, range: IntRange): Int? = if (has(name)) whole(name, range) else null

    fun fraction(name: String): Double {
        val number = literal(name).takeIf(NUMBER::matches)?.toDouble()
        return if (number != null && number in 0.0..1.0) number else refuse("A fraction is outside 0 to 1.")
    }

    fun request(name: String): UInt = whole(name, 0..UInt.MAX_VALUE.toLong()).toUInt()

    fun <T : WireNamed> named(name: String, values: List<T>): T =
        namedOrNull(name, values) ?: refuse("A field has an unknown value.")

    fun <T : WireNamed> namedOrNull(name: String, values: List<T>): T? {
        val text = (fields[name] as? JsonPrimitive)?.takeIf { it.isString }?.content
        return values.find { it.wireName == text }
    }

    fun texts(name: String): List<String> = array(name).map(::textOf)

    fun wholes(name: String, range: LongRange): List<Long> = array(name).map { wholeOf(it, range) }

    fun objects(name: String): List<JsonFields> = array(name).map(::of)

    private fun array(name: String) = value(name) as? JsonArray ?: refuse("A field is not a list.")

    private fun value(name: String): JsonElement = fields[name] ?: refuse("A field is missing.")

    private fun wholeOf(value: JsonElement, range: LongRange): Long {
        val number = literalOf(value).takeIf(WHOLE_NUMBER::matches)?.toLongOrNull()
        return if (number != null && number in range) number else refuse("A number is outside its range.")
    }

    private fun literal(name: String): String = literalOf(value(name))

    private fun literalOf(value: JsonElement): String {
        return if (value is JsonPrimitive && !value.isString) value.content else refuse("A field has the wrong type.")
    }

    private fun textOf(value: JsonElement): String {
        if (value !is JsonPrimitive || !value.isString) refuse("A field is not a text.")
        return if (Unicode.isWellFormed(value.content)) value.content else refuse("A text is not valid Unicode.")
    }

    companion object {
        private val WHOLE_NUMBER = Regex("-?(0|[1-9][0-9]*)")
        private val NUMBER = Regex("-?(0|[1-9][0-9]*)(\\.[0-9]+)?([eE][+-]?[0-9]+)?")

        fun read(content: ByteArray): JsonFields = of(parse(content))

        private fun of(element: JsonElement) = JsonFields(element as? JsonObject ?: refuse("The content is not an object."))

        private fun parse(content: ByteArray): JsonElement {
            try {
                return Json.parseToJsonElement(Unicode.decode(content))
            } catch (_: IllegalArgumentException) {
                refuse("The content is not JSON.")
            }
        }
    }
}
