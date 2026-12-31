package io.github.hlgaukll.lazycontrol.control

enum class DeviceAction(internal val leavesField: Boolean = false) {
    BACK(true), HOME(true), RECENT_APPS(true), VOLUME_UP, VOLUME_DOWN, MUTE, PLAY_OR_PAUSE, STOP, NEXT, PREVIOUS
}
