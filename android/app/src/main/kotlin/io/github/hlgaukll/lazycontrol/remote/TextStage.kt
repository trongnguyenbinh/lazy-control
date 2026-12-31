package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.KeyPress

interface TextStage {
    fun tellField()

    fun commit(text: String)

    fun textBeforeCursor(length: Int): String?

    fun deleteBefore(length: Int)

    fun press(key: KeyPress)

    fun performAction()
}
