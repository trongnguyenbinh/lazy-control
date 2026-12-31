package io.github.hlgaukll.lazycontrol.pictures

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.DueTime
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.MirrorPeer
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class HeldPictures internal constructor(private val clock: Clock) {
    private class Album {
        val held = LinkedHashMap<PictureName, SmallPicture>()
        val open = LinkedHashMap<PictureName, Long>()
        val waiting = LinkedHashSet<PictureName>()
        var peer: MirrorPeer? = null
    }

    private val albums = HashMap<String, Album>()
    private val shown = MutableStateFlow(emptyMap<String, Map<PictureName, SmallPicture>>())
    private val due = DueTime(clock)

    val view: StateFlow<Map<String, Map<PictureName, SmallPicture>>> = shown.asStateFlow()

    @Synchronized
    fun want(pcId: String, name: PictureName) {
        val album = albums[pcId] ?: return
        val picture = album.held.remove(name)
        when {
            picture != null -> album.held[name] = picture
            album.peer != null && name !in album.open && album.waiting.size < MAX_PICTURES -> album.waiting += name
        }
        update()
    }

    @Synchronized
    internal fun connected(peer: MirrorPeer) {
        val album = albums.getOrPut(peer.id) { Album() }
        album.peer = peer
        forgetQuestions(album)
    }

    @Synchronized
    internal fun disconnected(peer: MirrorPeer) {
        val album = albums[peer.id]?.takeIf { it.peer === peer } ?: return
        album.peer = null
        forgetQuestions(album)
        update()
    }

    @Synchronized
    internal fun received(peer: MirrorPeer, picture: SmallPicture) {
        val album = albums[peer.id]?.takeIf { it.peer === peer } ?: return
        if (album.open.remove(picture.name) == null) return
        album.held[picture.name] = picture
        if (album.held.size > MAX_PICTURES) album.held.remove(album.held.keys.first())
        update()
    }

    @Synchronized
    internal fun keepOnly(pcIds: Set<String>) {
        for ((pcId, album) in albums) {
            if (pcId in pcIds) continue
            album.held.clear()
            forgetQuestions(album)
        }
        albums.entries.removeAll { (pcId, album) -> pcId !in pcIds && album.peer == null }
        update()
    }

    internal suspend fun run(): Unit = due.run(::refresh)

    @Synchronized
    internal fun refresh() = update()

    private fun forgetQuestions(album: Album) {
        album.open.clear()
        album.waiting.clear()
    }

    private fun update() {
        val now = clock.milliseconds()
        for (album in albums.values) {
            album.open.values.removeAll { it <= now }
            val peer = album.peer ?: continue
            while (album.open.size < MAX_QUESTIONS && album.waiting.isNotEmpty()) ask(peer, album, now)
        }
        due.set(albums.values.flatMap { it.open.values }.minOrNull())
        shown.value = albums.filterValues { it.held.isNotEmpty() }.mapValues { it.value.held.toMap() }
    }

    private fun ask(peer: MirrorPeer, album: Album, now: Long) {
        val name = album.waiting.first()
        album.waiting -= name
        album.open[name] = now + ANSWER_LIMIT
        peer.post(Message(MessageType.IMAGE_ASK, name.write()))
    }

    private companion object {
        const val MAX_PICTURES = 64
        const val MAX_QUESTIONS = 10
        const val ANSWER_LIMIT = 10_000L
    }
}
