package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.control.ControlState
import io.github.hlgaukll.lazycontrol.control.EdgePosition
import io.github.hlgaukll.lazycontrol.control.Entry
import io.github.hlgaukll.lazycontrol.control.InputReport
import io.github.hlgaukll.lazycontrol.control.ScreenEdge
import io.github.hlgaukll.lazycontrol.control.WrittenText
import io.github.hlgaukll.lazycontrol.files.ItemsPage
import io.github.hlgaukll.lazycontrol.files.ListRequest
import io.github.hlgaukll.lazycontrol.files.Offer
import io.github.hlgaukll.lazycontrol.files.OfferState
import io.github.hlgaukll.lazycontrol.files.ReadFailure
import io.github.hlgaukll.lazycontrol.files.ReadRequest
import io.github.hlgaukll.lazycontrol.look.ContentRequest
import io.github.hlgaukll.lazycontrol.look.ContentState
import io.github.hlgaukll.lazycontrol.look.LookMoment
import io.github.hlgaukll.lazycontrol.notices.Notice
import io.github.hlgaukll.lazycontrol.notices.NoticeAct
import io.github.hlgaukll.lazycontrol.notices.NoticeDone
import io.github.hlgaukll.lazycontrol.notices.NoticeGone
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import io.github.hlgaukll.lazycontrol.playing.PlayerCommand
import io.github.hlgaukll.lazycontrol.playing.PlayingState
import java.io.DataInputStream
import java.io.InputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

class Message(val type: MessageType, val content: ByteArray = ByteArray(0)) {
    init {
        require(content.size in type.sizes) { "$type cannot hold ${content.size} bytes." }
    }

    fun write(): ByteArray = ByteBuffer.allocate(HEADER_SIZE + content.size).order(ByteOrder.LITTLE_ENDIAN)
        .putInt(content.size).put(type.number.toByte()).put(content).array()

    private fun check() {
        when (type) {
            MessageType.HELLO -> Hello.read(content)
            MessageType.ENTER -> Entry.read(content)
            MessageType.REPORT -> InputReport.read(content)
            MessageType.EDGE -> EdgePosition.read(content)
            MessageType.PLACE -> ScreenEdge.read(content)
            MessageType.ENTER_REPLY, MessageType.BLOCKED, MessageType.FILES_ON, MessageType.CLIPBOARD_ON,
            MessageType.NOTICES_ON, MessageType.PLAYING_ON -> Flag.read(content)
            MessageType.OFFER -> Offer.read(content)
            MessageType.OFFER_STATE -> OfferState.read(content)
            MessageType.LIST -> ListRequest.read(content)
            MessageType.ITEMS -> ItemsPage.read(content)
            MessageType.READ -> ReadRequest.read(content)
            MessageType.READ_FAILED -> ReadFailure.read(content)
            MessageType.MANAGE_STATE -> ManageState.check(content)
            MessageType.MANAGE -> ManageCommand.read(content)
            MessageType.MANAGE_REPLY -> ManageReply.read(content)
            MessageType.TEXT -> Unicode.decode(content)
            MessageType.CONTROL_STATE -> ControlState.read(content)
            MessageType.WRITE -> WrittenText.read(content)
            MessageType.NOTICE -> Notice.read(content)
            MessageType.NOTICE_GONE -> NoticeGone.read(content)
            MessageType.NOTICE_ACT -> NoticeAct.read(content)
            MessageType.NOTICE_DONE -> NoticeDone.read(content)
            MessageType.PLAYING -> PlayingState.read(content)
            MessageType.PLAYING_ACT -> PlayerCommand.read(content)
            MessageType.IMAGE -> SmallPicture.read(content)
            MessageType.CONTENT_STATE -> ContentState.check(content)
            MessageType.CONTENT_ON -> LookMoment.read(content)
            MessageType.CONTENT_ASK, MessageType.PICTURE_ASK, MessageType.CONTENT_ACT -> ContentRequest.read(this)
            MessageType.CONTENT_CANCEL -> ContentRequest.readCancel(content)
            MessageType.PAIR_HASH, MessageType.PAIR_NUMBER, MessageType.PAIR_CONFIRM, MessageType.ALIVE, MessageType.LEAVE,
            MessageType.TAKE_BACK, MessageType.PICTURE, MessageType.BYTES, MessageType.IMAGE_ASK,
            MessageType.CONTENT_PAGE, MessageType.CONTENT_FAILED, MessageType.PICTURE_GIVEN, MessageType.CONTENT_CHANGED, MessageType.CONTENT_DONE -> Unit
        }
    }

    companion object {
        private const val HEADER_SIZE = 5
        private const val MAX_LATER_SIZE = 65_536

        fun read(input: InputStream, allowed: Set<MessageType>): Message {
            val source = DataInputStream(input)
            while (true) {
                val header = ByteArray(HEADER_SIZE)
                source.readFully(header)
                val values = ByteBuffer.wrap(header).order(ByteOrder.LITTLE_ENDIAN)
                val size = values.getInt()
                val number = values.get().toUByte().toInt()
                val type = MessageType.of(number)
                checkSize(type, number, size)
                if (type != null && type !in allowed) refuse("$type is not allowed here.")
                val content = ByteArray(size)
                source.readFully(content)
                if (type != null) return Message(type, content).apply { check() }
            }
        }

        private fun checkSize(type: MessageType?, number: Int, size: Int) {
            val fits = if (type != null) size in type.sizes else MessageType.isLater(number) && size in 0..MAX_LATER_SIZE
            if (!fits) refuse("A message of type $number has a size that is not allowed.")
        }
    }
}
