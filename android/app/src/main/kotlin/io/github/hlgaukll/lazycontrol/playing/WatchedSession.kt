package io.github.hlgaukll.lazycontrol.playing

import android.graphics.Bitmap
import android.media.MediaMetadata
import android.media.session.MediaController
import android.media.session.PlaybackState
import android.os.Handler
import android.os.SystemClock
import io.github.hlgaukll.lazycontrol.notices.AppFacts
import io.github.hlgaukll.lazycontrol.notices.coverOf
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture

internal class WatchedSession(val controller: MediaController, private val apps: AppFacts, private val changed: () -> Unit) : MediaController.Callback() {
    @Volatile
    private var metadata: MediaMetadata? = controller.metadata

    @Volatile
    private var state: PlaybackState? = controller.playbackState
    private var drawnFrom: MediaMetadata? = null
    private var cover: SmallPicture? = null

    val motion: PlayerMotion get() = motionOf(state?.state)

    fun start(handler: Handler) = controller.registerCallback(this, handler)

    fun stop() = controller.unregisterCallback(this)

    override fun onMetadataChanged(metadata: MediaMetadata?) {
        this.metadata = metadata
        changed()
    }

    override fun onPlaybackStateChanged(state: PlaybackState?) {
        this.state = state
        changed()
    }

    override fun onSessionDestroyed() {
        state = null
        changed()
    }

    fun read(): LocalPlayer? {
        val state = state ?: return null
        val metadata = metadata
        val motion = motionOf(state.state)
        if (motion == PlayerMotion.NONE) return null
        return LocalPlayer(
            apps.nameOf(controller.packageName),
            controller.packageName,
            motion != PlayerMotion.PAUSED,
            metadata.text(MediaMetadata.METADATA_KEY_TITLE, MediaMetadata.METADATA_KEY_DISPLAY_TITLE),
            metadata.text(MediaMetadata.METADATA_KEY_ARTIST, MediaMetadata.METADATA_KEY_ALBUM_ARTIST, MediaMetadata.METADATA_KEY_DISPLAY_SUBTITLE),
            state.position.takeIf { it >= 0 },
            state.lastPositionUpdateTime.takeIf { it > 0 } ?: SystemClock.elapsedRealtime(),
            metadata?.getLong(MediaMetadata.METADATA_KEY_DURATION),
            if (motion == PlayerMotion.PLAYING) state.playbackSpeed.toDouble() else 0.0,
            actionsOf(state.actions),
            coverFrom(metadata)
        )
    }

    private fun MediaMetadata?.text(vararg keys: String): String? = keys.firstNotNullOfOrNull { this?.getText(it)?.toString()?.ifBlank { null } }

    private fun coverFrom(metadata: MediaMetadata?): SmallPicture? {
        if (metadata !== drawnFrom) {
            drawnFrom = metadata
            cover = metadata?.let(::bitmapOf)?.let(::coverOf)
        }
        return cover
    }

    private fun bitmapOf(metadata: MediaMetadata): Bitmap? =
        listOf(MediaMetadata.METADATA_KEY_ART, MediaMetadata.METADATA_KEY_ALBUM_ART, MediaMetadata.METADATA_KEY_DISPLAY_ICON)
            .firstNotNullOfOrNull { metadata.getBitmap(it) }
}
