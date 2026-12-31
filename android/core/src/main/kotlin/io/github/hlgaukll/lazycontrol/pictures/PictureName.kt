package io.github.hlgaukll.lazycontrol.pictures

import io.github.hlgaukll.lazycontrol.link.Hex
import io.github.hlgaukll.lazycontrol.link.refuse
import java.security.MessageDigest

data class PictureName(val hex: String) {
    init {
        require(Hex.isLowerCase(hex, LENGTH)) { "The name of a picture is not valid." }
    }

    internal fun write(): ByteArray = hex.hexToByteArray()

    companion object {
        internal const val SIZE = 16
        private const val LENGTH = 2 * SIZE

        internal fun of(png: ByteArray): PictureName =
            PictureName(MessageDigest.getInstance("SHA-256").digest(png).copyOf(SIZE).toHexString())

        internal fun read(content: ByteArray): PictureName = PictureName(content.copyOf(SIZE).toHexString())

        internal fun read(text: String): PictureName =
            if (Hex.isLowerCase(text, LENGTH)) PictureName(text) else refuse("The name of a picture is not valid.")
    }
}
