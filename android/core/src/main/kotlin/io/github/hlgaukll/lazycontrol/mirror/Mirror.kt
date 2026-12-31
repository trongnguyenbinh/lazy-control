package io.github.hlgaukll.lazycontrol.mirror

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.KnownPc
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.MirrorPeer
import io.github.hlgaukll.lazycontrol.notices.EchoMemory
import io.github.hlgaukll.lazycontrol.notices.Notice
import io.github.hlgaukll.lazycontrol.notices.NoticeAct
import io.github.hlgaukll.lazycontrol.notices.NoticeActor
import io.github.hlgaukll.lazycontrol.notices.NoticeDone
import io.github.hlgaukll.lazycontrol.notices.NoticeGone
import io.github.hlgaukll.lazycontrol.notices.NoticeSource
import io.github.hlgaukll.lazycontrol.notices.NoticeViewer
import io.github.hlgaukll.lazycontrol.pictures.HeldPictures
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import io.github.hlgaukll.lazycontrol.playing.PlayerActor
import io.github.hlgaukll.lazycontrol.playing.PlayerCommand
import io.github.hlgaukll.lazycontrol.playing.PlayerSource
import io.github.hlgaukll.lazycontrol.playing.PlayerViewer
import io.github.hlgaukll.lazycontrol.playing.PlayingState
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.launch

class Mirror(clock: Clock, noticeActor: NoticeActor, playerActor: PlayerActor, codeWords: List<String>) {
    private val echoes = EchoMemory(clock)
    val pictures = HeldPictures(clock)
    val noticeSource = NoticeSource(clock, noticeActor, codeWords, echoes)
    val noticeViewer = NoticeViewer(clock, echoes, pictures)
    val playerSource = PlayerSource(clock, playerActor)
    val playerViewer = PlayerViewer(clock, pictures)

    @Volatile
    private var known = emptyList<KnownPc>()

    fun showPlayers(isOn: Boolean) {
        playerViewer.setWanted(isOn)
        dropPictures()
    }

    internal fun connected(peer: MirrorPeer) {
        pictures.connected(peer)
        noticeSource.connected(peer)
        playerSource.connected(peer)
        noticeViewer.connected(peer)
        playerViewer.connected(peer)
    }

    internal fun disconnected(peer: MirrorPeer) {
        noticeViewer.disconnected(peer)
        playerViewer.disconnected(peer)
        noticeSource.disconnected(peer)
        playerSource.disconnected(peer)
        pictures.disconnected(peer)
    }

    internal fun received(peer: MirrorPeer, message: Message) {
        val content = message.content
        when (message.type) {
            MessageType.NOTICES_ON -> noticeSource.turned(peer, Flag.read(content))
            MessageType.NOTICE -> noticeViewer.received(peer, Notice.read(content))
            MessageType.NOTICE_GONE -> noticeViewer.gone(peer, NoticeGone.read(content))
            MessageType.NOTICE_ACT -> noticeSource.received(peer, NoticeAct.read(content))
            MessageType.NOTICE_DONE -> noticeViewer.answered(peer, NoticeDone.read(content))
            MessageType.PLAYING_ON -> playerSource.turned(peer, Flag.read(content))
            MessageType.PLAYING -> playerViewer.received(peer, PlayingState.read(content))
            MessageType.PLAYING_ACT -> playerSource.received(peer, PlayerCommand.read(content))
            MessageType.IMAGE_ASK -> peer.askedPictures.ask(PictureName.read(content))
            MessageType.IMAGE -> pictures.received(peer, SmallPicture.read(content))
            else -> Unit
        }
    }

    internal suspend fun serve(peer: MirrorPeer, send: suspend (Message, () -> Boolean) -> Unit): Unit = coroutineScope {
        launch { noticeSource.serve(peer, send) }
        launch { playerSource.serve(peer, send) }
    }

    internal suspend fun servePictures(peer: MirrorPeer, send: suspend (Message, () -> Boolean) -> Unit) =
        peer.askedPictures.serve({ noticeSource.iconFor(peer, it) ?: playerSource.coverFor(peer, it) }, send)

    internal fun refresh(known: List<KnownPc>) {
        this.known = known
        val ids = known.map { it.id }.toSet()
        noticeSource.refresh(ids)
        playerSource.refresh()
        noticeViewer.refresh(known)
        playerViewer.keepOnly(ids)
        dropPictures()
    }

    private fun dropPictures() =
        pictures.keepOnly(known.filter { it.mirror.showsNotices || playerViewer.isWanted }.map { it.id }.toSet())

    internal suspend fun run(): Unit = coroutineScope {
        launch { pictures.run() }
        launch { noticeSource.run() }
        launch { noticeViewer.run() }
    }
}
