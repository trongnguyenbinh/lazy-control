package io.github.hlgaukll.lazycontrol.ring

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioTrack
import android.app.NotificationManager

internal class RingSound(context: Context) {
    private val audio = context.getSystemService(AudioManager::class.java)
    private val notices = context.getSystemService(NotificationManager::class.java)
    private var track: AudioTrack? = null
    private var volume: AlarmVolume? = null

    val isPossible: Boolean
        get() = audio.mode == AudioManager.MODE_NORMAL && notices.currentInterruptionFilter != NotificationManager.INTERRUPTION_FILTER_NONE

    fun start() {
        val samples = RingTone.oneSecond()
        val tone = AudioTrack.Builder()
            .setAudioAttributes(
                AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build()
            )
            .setAudioFormat(
                AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT).setSampleRate(RingTone.RATE)
                    .setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build()
            )
            .setTransferMode(AudioTrack.MODE_STATIC)
            .setBufferSizeInBytes(samples.size * Short.SIZE_BYTES)
            .build()
        track = tone
        check(tone.write(samples, 0, samples.size) == samples.size) { "The tone was not taken." }
        check(tone.setLoopPoints(0, samples.size, ENDLESS) == AudioTrack.SUCCESS) { "The tone cannot be repeated." }
        raise()
        tone.play()
    }

    fun stop() {
        track?.release()
        track = null
        val raised = volume ?: return
        volume = null
        raised.afterwards(audio.getStreamVolume(AudioManager.STREAM_ALARM))?.let(::setVolume)
    }

    private fun raise() {
        val current = audio.getStreamVolume(AudioManager.STREAM_ALARM)
        val max = audio.getStreamMaxVolume(AudioManager.STREAM_ALARM)
        volume = AlarmVolume.raise(current, max, audio.isVolumeFixed)?.also { setVolume(it.raised) }
    }

    private fun setVolume(volume: Int) = try {
        audio.setStreamVolume(AudioManager.STREAM_ALARM, volume, 0)
    } catch (_: SecurityException) {
        Unit
    }

    private companion object {
        const val ENDLESS = -1
    }
}
