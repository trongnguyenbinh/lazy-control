package io.github.hlgaukll.lazycontrol.clip

fun interface ClipSource {
    suspend fun read(): ClipReading
}
