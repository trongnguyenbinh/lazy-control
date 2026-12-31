package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

internal class PairingDesk(
    private val ownId: String,
    private val connector: Connector,
    private val known: KnownPcs,
    private val nearby: NearbyList,
    private val events: LinkEvents,
    private val clock: Clock,
    private val times: LinkTimes
) {
    private class Started(val run: PairingRun, val address: PcAddress, val expectedId: String?) {
        val ended = Job()

        fun isWith(connection: Connection) =
            if (expectedId != null) expectedId == connection.peerId else address.host == connection.remoteHost
    }

    private val gate = PairingGate(clock)
    private val shown = MutableStateFlow<PairingView?>(null)

    @Volatile
    private var current: PairingRun? = null

    @Volatile
    private var started: Started? = null

    val view: StateFlow<PairingView?> = shown.asStateFlow()

    var isOpen: Boolean by gate::isOpen

    fun confirm(digits: String) {
        current?.confirm(digits)
    }

    fun cancel() {
        current?.stop(PairingResult.CANCELLED)
    }

    suspend fun start(address: PcAddress, expectedId: String?): PairingResult {
        if (!gate.tryStart()) return PairingResult.BUSY
        val run = PairingRun(ownId, shown, events)
        current = run
        val own = Started(run, address, expectedId)
        started = own
        try {
            return run.perform {
                connector.dial(address, expectedId, Purpose.PAIR, "") { connection, hello -> complete(run, connection, hello, address) }
            }
        } finally {
            started = null
            current = null
            gate.end()
            own.ended.complete()
        }
    }

    suspend fun accept(connection: Connection, hello: Hello) {
        giveWay(connection)
        if (!gate.tryAccept()) return
        val run = PairingRun(ownId, shown, events)
        current = run
        var result = PairingResult.FAILED
        try {
            result = run.perform {
                connector.greet(connection, Purpose.PAIR, "")
                complete(run, connection, hello, addressOf(connection))
            }
        } finally {
            current = null
            if (run.hasPeerHash) gate.count(result == PairingResult.PAIRED)
            gate.end()
        }
        if (run.hasPeerHash) events.tell(LinkEvent.PairingEnded(result, hello.name))
    }

    private suspend fun giveWay(connection: Connection) {
        val own = started ?: return
        if (!isOpen || ownId < connection.peerId || !own.isWith(connection)) return
        own.run.stop(PairingResult.CROSSED)
        own.ended.join()
    }

    private suspend fun complete(run: PairingRun, connection: Connection, hello: Hello, address: PcAddress): PairingResult {
        val rest = times.pairing - (clock.milliseconds() - connection.openedAt)
        within(rest) { run.exchange(connection, hello.name) }
        return try {
            known.paired(connection.peerId, hello, address)
            PairingResult.PAIRED
        } catch (error: IOException) {
            events.failed(error)
            PairingResult.FAILED
        }
    }

    private fun addressOf(connection: Connection) =
        nearby.find(connection.peerId)?.address ?: PcAddress(connection.remoteHost, PcAddress.PREFERRED_PORT)
}
