package io.github.hlgaukll.lazycontrol.pictures

import io.github.hlgaukll.lazycontrol.clipboard.PngHeader
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.refuse

class SmallPicture private constructor(val name: PictureName, val png: ByteArray) {
    internal fun toMessage() = Message(MessageType.IMAGE, name.write() + png)

    companion object {
        const val MAX_SIDE = 128
        val MAX_SIZE: Int = MessageType.IMAGE.sizes.last - PictureName.SIZE
        private val sides = 1L..MAX_SIDE

        fun of(png: ByteArray): SmallPicture? = if (isSmall(png)) SmallPicture(PictureName.of(png), png) else null

        internal fun read(content: ByteArray): SmallPicture {
            val picture = of(content.copyOfRange(PictureName.SIZE, content.size)) ?: refuse("The picture breaks the rules.")
            return if (picture.name == PictureName.read(content)) picture else refuse("The name does not belong to the picture.")
        }

        private fun isSmall(png: ByteArray) =
            png.size <= MAX_SIZE && PngHeader.faultOf(png) { width, height -> width in sides && height in sides } == null
    }
}
