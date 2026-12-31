package io.github.hlgaukll.lazycontrol.files

import kotlinx.coroutines.CompletableDeferred

class TestTimer : Timer {
    private class Sleeper(val length: Long, val until: Long) {
        val awake = CompletableDeferred<Unit>()
    }

    private val sleepers = mutableListOf<Sleeper>()
    private var time = 1_000_000L

    @Synchronized
    override fun now(): Long = time

    override fun date(): Long = 1_700_000_000_000

    override suspend fun sleep(milliseconds: Long) {
        val sleeper = synchronized(this) { Sleeper(milliseconds, time + milliseconds).also(sleepers::add) }
        try {
            sleeper.awake.await()
        } finally {
            synchronized(this) { sleepers.remove(sleeper) }
        }
    }

    @Synchronized
    fun sleeping(length: Long): Int = sleepers.count { it.length == length }

    @Synchronized
    fun advance(milliseconds: Long) {
        time += milliseconds
        sleepers.filter { it.until <= time }.forEach { it.awake.complete(Unit) }
    }
}
