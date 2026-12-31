package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.files.ItemsPage
import io.github.hlgaukll.lazycontrol.files.Piece
import io.github.hlgaukll.lazycontrol.files.ReadFailure
import io.github.hlgaukll.lazycontrol.files.ReadRequest

enum class MessageType(val number: Int, val sizes: IntRange, private val purpose: Purpose?) {
    HELLO(1, 0..1024, null),
    PAIR_HASH(2, 32..32, Purpose.PAIR),
    PAIR_NUMBER(3, 32..32, Purpose.PAIR),
    PAIR_CONFIRM(4, 0..0, Purpose.PAIR),
    ALIVE(5, 0..0, Purpose.SESSION),
    ENTER(6, 0..256, Purpose.SESSION),
    ENTER_REPLY(7, 1..1, Purpose.SESSION),
    LEAVE(8, 0..0, Purpose.SESSION),
    REPORT(9, 1..9, Purpose.SESSION),
    EDGE(10, 8..8, Purpose.SESSION),
    TAKE_BACK(11, 0..0, Purpose.SESSION),
    BLOCKED(12, 1..1, Purpose.SESSION),
    PLACE(13, 1..1, Purpose.SESSION),
    TEXT(14, 0..1_048_576, Purpose.DATA),
    PICTURE(15, 0..10_485_760, Purpose.DATA),
    FILES_ON(16, 1..1, Purpose.SESSION),
    OFFER(17, 0..4096, Purpose.SESSION),
    OFFER_STATE(18, 0..128, Purpose.SESSION),
    LIST(19, 0..256, Purpose.FILES),
    ITEMS(20, 0..ItemsPage.MAX_SIZE, Purpose.FILES),
    READ(21, ReadRequest.SIZE..ReadRequest.SIZE, Purpose.FILES),
    BYTES(22, Piece.HEADER_SIZE + 1..Piece.HEADER_SIZE + ReadRequest.MAX_LENGTH, Purpose.FILES),
    READ_FAILED(23, ReadFailure.SIZE..ReadFailure.SIZE, Purpose.FILES),
    MANAGE_STATE(24, 0..1024, Purpose.SESSION),
    MANAGE(25, 0..256, Purpose.SESSION),
    MANAGE_REPLY(26, 0..128, Purpose.SESSION),
    CONTROL_STATE(27, 0..128, Purpose.SESSION),
    WRITE(28, 1..15_000, Purpose.SESSION),
    CLIPBOARD_ON(29, 1..1, Purpose.SESSION),
    NOTICES_ON(30, 1..1, Purpose.SESSION),
    NOTICE(31, 0..10_240, Purpose.SESSION),
    NOTICE_GONE(32, 4..4, Purpose.SESSION),
    NOTICE_ACT(33, 0..8192, Purpose.SESSION),
    NOTICE_DONE(34, 5..5, Purpose.SESSION),
    PLAYING_ON(35, 1..1, Purpose.SESSION),
    PLAYING(36, 0..4096, Purpose.SESSION),
    PLAYING_ACT(37, 0..128, Purpose.SESSION),
    IMAGE_ASK(38, 16..16, Purpose.SESSION),
    IMAGE(39, 16..65_536, Purpose.DATA),
    CONTENT_STATE(60, 0..4096, Purpose.SESSION),
    CONTENT_ON(61, 4..4, Purpose.SESSION),
    CONTENT_ASK(62, 0..1024, Purpose.CONTENT),
    CONTENT_PAGE(63, 0..262_144, Purpose.CONTENT),
    CONTENT_FAILED(64, 5..5, Purpose.CONTENT),
    CONTENT_CANCEL(65, 4..4, Purpose.CONTENT),
    PICTURE_ASK(66, 9..9, Purpose.CONTENT),
    PICTURE_GIVEN(67, 5..2_097_156, Purpose.CONTENT),
    CONTENT_CHANGED(68, 1..1, Purpose.CONTENT),
    CONTENT_ACT(69, 0..16_384, Purpose.CONTENT),
    CONTENT_DONE(70, 0..256, Purpose.CONTENT);

    companion object {
        private val byNumber = entries.associateBy { it.number }

        fun of(number: Int): MessageType? = byNumber[number]

        fun isLater(number: Int): Boolean = number > 0 && number !in byNumber

        fun on(purpose: Purpose): Set<MessageType> = entries.filter { it.purpose == purpose }.toSet()
    }
}
