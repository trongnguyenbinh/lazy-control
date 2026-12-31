package io.github.hlgaukll.lazycontrol.remote

import android.accessibilityservice.AccessibilityService
import android.media.AudioManager
import android.os.Build
import android.view.KeyEvent
import io.github.hlgaukll.lazycontrol.control.DeviceAction
import io.github.hlgaukll.lazycontrol.control.GestureResult

internal class ActionStage(private val service: AccessibilityService) {
    private val audio = service.getSystemService(AudioManager::class.java)

    fun perform(action: DeviceAction): GestureResult {
        when (action) {
            DeviceAction.BACK -> return press(AccessibilityService.GLOBAL_ACTION_BACK)
            DeviceAction.HOME -> return press(AccessibilityService.GLOBAL_ACTION_HOME)
            DeviceAction.RECENT_APPS -> return press(AccessibilityService.GLOBAL_ACTION_RECENTS)
            DeviceAction.VOLUME_UP -> changeVolume(AudioManager.ADJUST_RAISE)
            DeviceAction.VOLUME_DOWN -> changeVolume(AudioManager.ADJUST_LOWER)
            DeviceAction.MUTE -> changeVolume(AudioManager.ADJUST_TOGGLE_MUTE)
            DeviceAction.PLAY_OR_PAUSE -> pressMediaKey(KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE)
            DeviceAction.STOP -> pressMediaKey(KeyEvent.KEYCODE_MEDIA_STOP)
            DeviceAction.NEXT -> pressMediaKey(KeyEvent.KEYCODE_MEDIA_NEXT)
            DeviceAction.PREVIOUS -> pressMediaKey(KeyEvent.KEYCODE_MEDIA_PREVIOUS)
        }
        return GestureResult.COMPLETED
    }

    private fun press(action: Int): GestureResult {
        val isMissing = Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && service.systemActions.none { it.id == action }
        return if (isMissing || service.performGlobalAction(action)) GestureResult.COMPLETED else GestureResult.REFUSED
    }

    private fun changeVolume(direction: Int) {
        try {
            audio.adjustStreamVolume(AudioManager.STREAM_MUSIC, direction, AudioManager.FLAG_SHOW_UI)
        } catch (_: SecurityException) {
            return
        }
    }

    private fun pressMediaKey(code: Int) {
        audio.dispatchMediaKeyEvent(KeyEvent(KeyEvent.ACTION_DOWN, code))
        audio.dispatchMediaKeyEvent(KeyEvent(KeyEvent.ACTION_UP, code))
    }
}
