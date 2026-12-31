package io.github.hlgaukll.lazycontrol.look

data class Looker(val id: String, val name: String)

fun interface LookSign {
    fun show(lookers: List<Looker>)
}
