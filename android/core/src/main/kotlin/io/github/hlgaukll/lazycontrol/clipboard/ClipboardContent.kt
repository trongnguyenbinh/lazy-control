package io.github.hlgaukll.lazycontrol.clipboard

import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.Unicode
import io.github.hlgaukll.lazycontrol.link.refuse

enum class ContentFault { EMPTY, TOO_LARGE, NOT_A_PICTURE }

sealed class ClipboardContent {
    abstract val fault: ContentFault?

    internal abstract fun toMessage(): Message

    class Text(val text: String) : ClipboardContent() {
        private val bytes by lazy { text.encodeToByteArray() }

        override val fault: ContentFault?
            get() = when {
                text.isEmpty() -> ContentFault.EMPTY
                text.length > MAX_TEXT || bytes.size > MAX_TEXT -> ContentFault.TOO_LARGE
                else -> null
            }

        override fun toMessage() = Message(MessageType.TEXT, bytes)
    }

    class Picture(val png: ByteArray) : ClipboardContent() {
        override val fault: ContentFault? get() = if (png.size > MAX_PICTURE) ContentFault.TOO_LARGE else PngHeader.faultOf(png)

        override fun toMessage() = Message(MessageType.PICTURE, png)
    }

    companion object {
        val MAX_TEXT: Int = MessageType.TEXT.sizes.last
        val MAX_PICTURE: Int = MessageType.PICTURE.sizes.last

        internal fun read(message: Message): ClipboardContent {
            val content = if (message.type == MessageType.TEXT) Text(Unicode.decode(message.content)) else Picture(message.content)
            if (content.fault != null) refuse("The clipboard content breaks the rules.")
            return content
        }
    }
}
