package io.github.hlgaukll.lazycontrol.remote

import android.text.InputType
import android.view.inputmethod.EditorInfo
import io.github.hlgaukll.lazycontrol.control.Field
import io.github.hlgaukll.lazycontrol.control.FieldKind

internal class Editor(
    private val inputType: Int,
    private val imeOptions: Int = EditorInfo.IME_ACTION_UNSPECIFIED,
    private val ownAction: Int? = null
) {
    val action: Int?
        get() {
            if (imeOptions and EditorInfo.IME_FLAG_NO_ENTER_ACTION != 0) return null
            val usual = imeOptions and EditorInfo.IME_MASK_ACTION
            return ownAction ?: usual.takeIf { it != EditorInfo.IME_ACTION_UNSPECIFIED && it != EditorInfo.IME_ACTION_NONE }
        }

    val field: Field get() = Field(kind, action != null)

    private val kind: FieldKind
        get() = when {
            inputType == InputType.TYPE_NULL -> FieldKind.KEYS_ONLY
            inputType and InputType.TYPE_MASK_CLASS in classesWithoutTelex -> FieldKind.PLAIN
            inputType and (InputType.TYPE_MASK_CLASS or InputType.TYPE_MASK_VARIATION) in textsWithoutTelex -> FieldKind.PLAIN
            else -> FieldKind.TEXT
        }

    companion object {
        private val classesWithoutTelex = setOf(InputType.TYPE_CLASS_NUMBER, InputType.TYPE_CLASS_PHONE, InputType.TYPE_CLASS_DATETIME)
        private val textsWithoutTelex = setOf(
            InputType.TYPE_TEXT_VARIATION_PASSWORD,
            InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD,
            InputType.TYPE_TEXT_VARIATION_WEB_PASSWORD,
            InputType.TYPE_TEXT_VARIATION_EMAIL_ADDRESS,
            InputType.TYPE_TEXT_VARIATION_WEB_EMAIL_ADDRESS
        ).map { InputType.TYPE_CLASS_TEXT or it }

        fun of(info: EditorInfo) = Editor(info.inputType, info.imeOptions, info.actionId.takeIf { info.actionLabel != null })
    }
}
