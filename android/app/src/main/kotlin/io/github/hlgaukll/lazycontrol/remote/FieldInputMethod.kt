package io.github.hlgaukll.lazycontrol.remote

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.InputMethod
import android.os.Build
import android.os.SystemClock
import android.view.InputDevice
import android.view.KeyCharacterMap
import android.view.KeyEvent
import android.view.inputmethod.EditorInfo
import androidx.annotation.RequiresApi
import io.github.hlgaukll.lazycontrol.control.KeyPress

@RequiresApi(Build.VERSION_CODES.TIRAMISU)
internal class FieldInputMethod(service: AccessibilityService, private val remote: RemoteControl) : InputMethod(service), TextStage {
    private val ownPackage = service.packageName

    override fun onStartInput(attribute: EditorInfo, restarting: Boolean) = tellField(attribute, restarting)

    override fun onFinishInput() = remote.inputChanged(null, isRestart = false)

    override fun tellField() = tellField(currentInputEditorInfo.takeIf { currentInputStarted }, isRestart = false)

    override fun commit(text: String) {
        currentInputConnection?.commitText(text, BEHIND_TEXT, null)
    }

    override fun textBeforeCursor(length: Int): String? {
        val found = currentInputConnection?.getSurroundingText(length, 0, 0) ?: return null
        return beforeCursor(found.text, found.selectionStart, found.selectionEnd, length)
    }

    override fun deleteBefore(length: Int) {
        currentInputConnection?.deleteSurroundingText(length, 0)
    }

    override fun press(key: KeyPress) {
        val connection = currentInputConnection ?: return
        val now = SystemClock.uptimeMillis()
        for (action in listOf(KeyEvent.ACTION_DOWN, KeyEvent.ACTION_UP)) connection.sendKeyEvent(eventOf(key, action, now))
    }

    override fun performAction() {
        val action = currentInputEditorInfo?.let { Editor.of(it).action } ?: return
        currentInputConnection?.performEditorAction(action)
    }

    private fun tellField(info: EditorInfo?, isRestart: Boolean) {
        val editor = info?.takeIf { it.packageName != ownPackage }?.let(Editor::of)
        remote.inputChanged(editor?.field, isRestart)
    }

    private fun eventOf(key: KeyPress, action: Int, time: Long) = KeyEvent(
        time, time, action, key.keyCode, 0, metaOf(key), KeyCharacterMap.VIRTUAL_KEYBOARD, 0,
        KeyEvent.FLAG_SOFT_KEYBOARD or KeyEvent.FLAG_KEEP_TOUCH_MODE, InputDevice.SOURCE_KEYBOARD
    )

    private companion object {
        const val BEHIND_TEXT = 1
    }
}
