package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Hex
import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.refuse
import java.security.SecureRandom

object OfferId {
    internal const val SIZE = 16
    private const val DIGITS_PER_BYTE = 2

    fun random(): String = ByteArray(SIZE).also(SecureRandom()::nextBytes).toHexString()

    fun isValid(id: String): Boolean = Hex.isLowerCase(id, SIZE * DIGITS_PER_BYTE)

    internal fun read(fields: JsonFields, name: String): String =
        fields.text(name).takeIf(::isValid) ?: refuse("The identifier of an offer is not valid.")
}
