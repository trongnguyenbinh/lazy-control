package io.github.hlgaukll.lazycontrol.pages.remote

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Rect
import android.os.Build
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.KeyEvent
import android.view.inputmethod.BaseInputConnection
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputConnection
import android.view.inputmethod.InputConnectionWrapper
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import io.github.hlgaukll.lazycontrol.steering.PcKey

@SuppressLint("ViewConstructor")
internal class RemoteField(context: Context, private val model: RemoteModel, private val focused: (Boolean) -> Unit) : EditText(context) {
    private var isInBatch = false
    private var isReplacing = false
    private var isPassword = false
    private val isReady: Boolean

    init {
        isSaveEnabled = false
        importantForAutofill = IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            importantForContentCapture = IMPORTANT_FOR_CONTENT_CAPTURE_NO_EXCLUDE_DESCENDANTS
        }
        inputType = PLAIN
        imeOptions = EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING or EditorInfo.IME_FLAG_NO_EXTRACT_UI or
            EditorInfo.IME_FLAG_NO_FULLSCREEN or EditorInfo.IME_FLAG_NO_ENTER_ACTION
        background = null
        maxLines = MAX_LINES
        setText(model.input.fieldText)
        setSelection(length())
        addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(text: CharSequence, start: Int, count: Int, after: Int) = Unit

            override fun onTextChanged(text: CharSequence, start: Int, before: Int, count: Int) = Unit

            override fun afterTextChanged(text: Editable) {
                if (!isInBatch) report()
            }
        })
        setOnEditorActionListener { _, _, event ->
            if (event == null) enter()
            event == null
        }
        isReady = true
    }

    fun setPassword(isOn: Boolean) {
        if (isOn == isPassword) return
        isPassword = isOn
        show(model.input.fieldText)
        inputType = if (isOn) SECRET else PLAIN
        if (!isOn) maxLines = MAX_LINES
        setSelection(length())
        restart()
    }

    fun takeRest() {
        if (isInBatch) return
        val shown = text.toString()
        val rest = model.input.fieldRest(shown) ?: model.input.fieldText
        if (rest == shown) return
        show(rest)
        restart()
    }

    private fun show(rest: String) {
        isReplacing = true
        setText(rest)
        setSelection(length())
        isReplacing = false
    }

    override fun onAttachedToWindow() {
        super.onAttachedToWindow()
        model.input.openText()
        takeRest()
    }

    override fun onDetachedFromWindow() {
        model.input.hideText()
        super.onDetachedFromWindow()
    }

    override fun onBeginBatchEdit() {
        super.onBeginBatchEdit()
        isInBatch = true
    }

    override fun onEndBatchEdit() {
        super.onEndBatchEdit()
        isInBatch = false
        report()
    }

    override fun onSelectionChanged(start: Int, end: Int) {
        super.onSelectionChanged(start, end)
        if (isReady && !isInBatch && !isReplacing && (start != length() || end != length())) setSelection(length())
    }

    override fun onFocusChanged(hasFocus: Boolean, direction: Int, previous: Rect?) {
        super.onFocusChanged(hasFocus, direction, previous)
        if (isReady) focused(hasFocus)
    }

    override fun onKeyDown(code: Int, event: KeyEvent): Boolean = when {
        code == KeyEvent.KEYCODE_ENTER || code == KeyEvent.KEYCODE_NUMPAD_ENTER -> {
            if (event.repeatCount == 0) enter()
            true
        }
        code == KeyEvent.KEYCODE_DEL && length() == 0 -> {
            model.input.tap(PcKey.BACKSPACE, event.repeatCount > 0)
            true
        }
        else -> {
            if (event.repeatCount == 0) model.input.keyStarted()
            super.onKeyDown(code, event)
        }
    }

    override fun onKeyUp(code: Int, event: KeyEvent): Boolean =
        code == KeyEvent.KEYCODE_ENTER || code == KeyEvent.KEYCODE_NUMPAD_ENTER || super.onKeyUp(code, event)

    override fun onCreateInputConnection(info: EditorInfo): InputConnection? =
        super.onCreateInputConnection(info)?.let(::Edits)

    private fun enter() {
        model.enter()
        takeRest()
    }

    private fun report() {
        if (!isReady || isReplacing) return
        val content = text ?: return
        val composing = BaseInputConnection.getComposingSpanStart(content)
        model.typed(content.toString(), if (composing < 0) content.length else composing)
        takeRest()
    }

    private fun restart() = context.getSystemService(InputMethodManager::class.java).restartInput(this)

    private inner class Edits(target: InputConnection) : InputConnectionWrapper(target, false) {
        override fun commitText(text: CharSequence, position: Int): Boolean {
            if (text.toString() != "\n") return super.commitText(text, position)
            finishComposingText()
            enter()
            return true
        }

        override fun deleteSurroundingText(before: Int, after: Int): Boolean =
            deletesOnPc(before) || super.deleteSurroundingText(before, after)

        override fun deleteSurroundingTextInCodePoints(before: Int, after: Int): Boolean =
            deletesOnPc(before) || super.deleteSurroundingTextInCodePoints(before, after)

        private fun deletesOnPc(before: Int): Boolean {
            val isEmpty = before > 0 && length() == 0
            if (isEmpty) model.input.tap(PcKey.BACKSPACE)
            return isEmpty
        }
    }

    private companion object {
        const val MAX_LINES = 4
        const val PLAIN = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE
        const val SECRET = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD
    }
}
