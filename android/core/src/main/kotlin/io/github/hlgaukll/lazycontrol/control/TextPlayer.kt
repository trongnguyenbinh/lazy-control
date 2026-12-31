package io.github.hlgaukll.lazycontrol.control

interface TextPlayer {
    fun commit(text: String)

    fun replace(change: WordChange)

    fun press(key: KeyPress)

    fun performAction()
}
