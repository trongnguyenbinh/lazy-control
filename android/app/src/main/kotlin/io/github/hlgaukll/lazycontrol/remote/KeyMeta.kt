package io.github.hlgaukll.lazycontrol.remote

import android.view.KeyEvent
import io.github.hlgaukll.lazycontrol.control.KeyPress

internal fun metaOf(key: KeyPress): Int {
    var meta = 0
    if (key.hasShift) meta = meta or KeyEvent.META_SHIFT_ON or KeyEvent.META_SHIFT_LEFT_ON
    if (key.hasCtrl) meta = meta or KeyEvent.META_CTRL_ON or KeyEvent.META_CTRL_LEFT_ON
    if (key.hasAlt) meta = meta or KeyEvent.META_ALT_ON or KeyEvent.META_ALT_LEFT_ON
    if (key.hasCapsLock) meta = meta or KeyEvent.META_CAPS_LOCK_ON
    return meta
}
