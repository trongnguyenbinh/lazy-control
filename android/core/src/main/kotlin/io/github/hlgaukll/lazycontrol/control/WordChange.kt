package io.github.hlgaukll.lazycontrol.control

class WordChange(val word: String, val removed: Int, val text: String, val typed: String) {
    override fun toString(): String = "WordChange"
}
