package io.github.hlgaukll.lazycontrol.pages.clipboard

import androidx.annotation.StringRes
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.clip.ClipNote
import io.github.hlgaukll.lazycontrol.clip.NotSent

@StringRes
internal fun textOf(reason: NotSent): Int = when (reason) {
    NotSent.PRIVATE -> R.string.clipboard_private
    NotSent.FROM_PC -> R.string.clipboard_from_pc
    NotSent.NOTHING -> R.string.clipboard_nothing
    NotSent.FILES -> R.string.clipboard_files
    NotSent.TEXT_TOO_LARGE -> R.string.clipboard_text_too_large
    NotSent.PICTURE_TOO_LARGE -> R.string.clipboard_picture_too_large
    NotSent.NOT_READ -> R.string.clipboard_not_read
    NotSent.NOT_ALLOWED -> R.string.clipboard_not_allowed
    NotSent.PC_REFUSES -> R.string.clipboard_pc_refuses
    NotSent.PC_TOO_OLD -> R.string.clipboard_pc_too_old
    NotSent.NOT_CONNECTED -> R.string.clipboard_not_connected
    NotSent.LOST -> R.string.clipboard_lost
    NotSent.CONTROLLED -> R.string.clipboard_controlled
}

@StringRes
internal fun textOf(note: ClipNote): Int = when (note) {
    ClipNote.TOO_LONG -> R.string.clipboard_received_too_long
    ClipNote.REFUSED -> R.string.clipboard_received_refused
}
