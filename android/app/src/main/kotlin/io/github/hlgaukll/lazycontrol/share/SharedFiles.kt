package io.github.hlgaukll.lazycontrol.share

internal fun <T> sharedFiles(streams: List<T>, hasText: Boolean, inClip: () -> List<T>): List<T> =
    if (streams.isEmpty() && !hasText) inClip() else streams
