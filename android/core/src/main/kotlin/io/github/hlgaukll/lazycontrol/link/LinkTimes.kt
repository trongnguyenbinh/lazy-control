package io.github.hlgaukll.lazycontrol.link

data class LinkTimes(
    val hello: Long = 10_000,
    val connect: Long = 3_000,
    val pairing: Long = 60_000,
    val alive: Long = 5_000,
    val silence: Long = 15_000,
    val secondDial: Long = 3_000,
    val retry: Long = 5_000,
    val filesRetry: Long = 5_000,
    val contentRetry: Long = 5_000,
    val contentSteady: Long = 10_000,
    val lookWait: Long = 5_000,
    val announce: Long = 3_000,
    val forget: Long = 10_000,
    val afterUse: Long = 60_000,
    val shortestRetry: Long = 1_000,
    val controlAlive: Long = 250,
    val controlSilence: Long = 1_000,
    val farewell: Long = 200
)
