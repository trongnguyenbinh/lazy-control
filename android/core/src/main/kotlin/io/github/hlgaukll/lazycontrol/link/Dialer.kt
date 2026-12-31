package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import java.security.SecureRandom
import kotlinx.coroutines.Job
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

internal class Dialer(
    private val ownId: String,
    private val connector: Connector,
    private val known: KnownPcs,
    private val nearby: NearbyList,
    private val sessions: Sessions,
    private val surroundings: SessionSurroundings,
    private val events: LinkEvents
) {
    private val times = surroundings.times
    private val clock = surroundings.clock

    suspend fun run(): Unit = coroutineScope {
        val keepers = HashMap<String, Job>()
        known.all.map { pcs -> pcs.map { it.id }.toSet() }.distinctUntilChanged().collect { ids ->
            (keepers.keys - ids).forEach { keepers.remove(it)?.cancel() }
            (ids - keepers.keys).forEach { keepers[it] = launch { keepConnected(it) } }
        }
    }

    private suspend fun keepConnected(id: String) {
        var warnedAfter: Int? = null
        while (true) {
            sessions.awaitNone(id)
            addressesOf(id).first { it.isNotEmpty() }
            delay(if (ownId < id) 0 else times.secondDial)
            if (sessions.find(id) != null) continue
            val seen = appearanceOf(id).first()?.number ?: 0
            val stored = storedFor(id).first()
            val addresses = addressesOf(id).first()
            val start = clock.milliseconds()
            val round = DialRound(stored, addresses, seen, appearanceOf(id), clock, times.shortestRetry)
            ignoringLostConnection(events::failed) {
                connector.trace.tell(LinkStep.ROUND, NotConnectedException())
                val held = sessions.countOf(id)
                val isWrong = dialEach(id, round)
                if (isWrong && warnedAfter != held) known.find(id)?.let { events.tell(LinkEvent.PairAgain(id, it.name)) }
                warnedAfter = held.takeIf { isWrong }
            }
            delay((round.lastDial ?: start) + times.shortestRetry - clock.milliseconds())
            withTimeoutOrNull(start + times.retry - clock.milliseconds()) {
                firstOf({ round.awaitAppearance() }) { storedFor(id).first { it.toSet() != stored.toSet() } }
            }
        }
    }

    private fun addressesOf(id: String): Flow<List<PcAddress>> = combine(appearanceOf(id), storedFor(id)) { appearance, stored ->
        (listOfNotNull(appearance?.address) + stored).distinct()
    }

    private fun appearanceOf(id: String): Flow<Appearance?> = nearby.appearances.map { it[id] }

    private fun storedFor(id: String): Flow<List<PcAddress>> = known.all.map { pcs -> pcs.find { it.id == id }?.addresses.orEmpty() }

    private suspend fun dialEach(id: String, round: DialRound): Boolean {
        var isWrong = false
        while (true) {
            val address = round.next() ?: return isWrong
            var isReached = false
            try {
                val limit = if (round.hasSeveral) times.connect else times.hello
                connector.dial(address, id, Purpose.SESSION, newToken(), { round.connect(address, it) }, limit) { control, hello ->
                    isReached = true
                    runSession(address, control, hello)
                }
            } catch (_: WrongCertificateException) {
                isWrong = true
            } catch (error: IOException) {
                if (isReached) throw error
            }
            if (isReached) return false
        }
    }

    private suspend fun runSession(address: PcAddress, control: Connection, hello: Hello) {
        val session = Session(control, hello, isOwn = true, surroundings)
        sessions.hold(session) {
            if (known.find(control.peerId) == null) return@hold
            connector.dial(address, control.peerId, Purpose.DATA, hello.session) { data, _ ->
                known.met(control.peerId, hello, address)
                connector.trace.during(LinkStep.DATA) {
                    session.run(
                        data,
                        openFiles = { use ->
                            connector.dial(address, control.peerId, Purpose.FILES, hello.session) { files, _ ->
                                connector.trace.during(LinkStep.FILES) { use(files) }
                            }
                        },
                        openContent = { look, use ->
                            connector.dial(address, control.peerId, Purpose.CONTENT, hello.session, look = look) { content, _ ->
                                connector.trace.during(LinkStep.CONTENT) { use(content) }
                            }
                        },
                        changed = { sessions.show(session) }
                    )
                }
            }
        }
    }

    private fun newToken() = ByteArray(TOKEN_SIZE).also(SecureRandom()::nextBytes).toHexString()

    private companion object {
        const val TOKEN_SIZE = 16
    }
}
