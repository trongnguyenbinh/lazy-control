package io.github.hlgaukll.lazycontrol.pages.general

data class GeneralState(val name: String = "", val version: String = "", val isStayingConnected: Boolean = false)

interface GeneralActions {
    fun setStayingConnected(isOn: Boolean)

    fun noticesRefused()
}
