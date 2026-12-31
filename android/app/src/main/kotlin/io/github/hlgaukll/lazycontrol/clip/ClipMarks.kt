package io.github.hlgaukll.lazycontrol.clip

internal object ClipMarks {
    const val SENSITIVE = "android.content.extra.IS_SENSITIVE"
    const val FROM_OTHER_DEVICE = "android.content.extra.IS_REMOTE_DEVICE"
    const val FROM_PC = "io.github.hlgaukll.lazycontrol.FROM_PC"

    fun refusalOf(isMarked: (String) -> Boolean): NotSent? = when {
        isMarked(FROM_PC) -> NotSent.FROM_PC
        isMarked(SENSITIVE) -> NotSent.PRIVATE
        else -> null
    }
}
