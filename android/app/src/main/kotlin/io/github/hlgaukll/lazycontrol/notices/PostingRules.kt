package io.github.hlgaukll.lazycontrol.notices

internal data class PostingRules(val mayPost: Boolean = true, val hidesText: Boolean = true, val isLocked: Boolean = false) {
    val isCovered: Boolean get() = hidesText && isLocked
}
