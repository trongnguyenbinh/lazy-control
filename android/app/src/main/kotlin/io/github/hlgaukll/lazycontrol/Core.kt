package io.github.hlgaukll.lazycontrol

import android.app.Application
import android.net.wifi.WifiManager
import android.os.Environment
import android.os.SystemClock
import io.github.hlgaukll.lazycontrol.connection.CoreDesk
import io.github.hlgaukll.lazycontrol.connection.CoreLink
import io.github.hlgaukll.lazycontrol.connection.CoreSockets
import io.github.hlgaukll.lazycontrol.content.DownloadFolder
import io.github.hlgaukll.lazycontrol.files.TransferHandler
import io.github.hlgaukll.lazycontrol.files.Transfers
import io.github.hlgaukll.lazycontrol.identity.PhoneKey
import io.github.hlgaukll.lazycontrol.identity.PhoneName
import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Identity
import io.github.hlgaukll.lazycontrol.link.Link
import io.github.hlgaukll.lazycontrol.network.LocalNetwork
import io.github.hlgaukll.lazycontrol.network.LocalSockets
import io.github.hlgaukll.lazycontrol.storage.PcFile
import io.github.hlgaukll.lazycontrol.storage.SafeFile
import java.io.File
import java.security.cert.X509Certificate
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.delay

class Core(application: Application, scope: CoroutineScope, network: LocalNetwork, wifi: WifiManager, shared: Shared) {
    private class Created(val link: Link, val transfers: Transfers)

    private val log = LinkLog(application)
    private val created = scope.async(Dispatchers.IO) { tryCreating { create(application, scope, network, wifi, shared) } }

    val link = CoreLink(scope, scope.async { created.await()?.link }, shared.clipboard.answers, shared.mirror.noticeSource.answers)
    val desk = CoreDesk(scope, scope.async { created.await()?.transfers })

    private suspend fun tryCreating(create: () -> Created): Created? {
        repeat(MAX_ATTEMPTS) {
            try {
                return create()
            } catch (error: Exception) {
                log.failed(CREATING, error)
                delay(RETRY_DELAY)
            }
        }
        return null
    }

    private fun create(
        application: Application, scope: CoroutineScope, network: LocalNetwork, wifi: WifiManager, shared: Shared
    ): Created {
        val key = PhoneKey().entry()
        val resolver = application.contentResolver
        val folder = DownloadFolder(resolver, Environment.getExternalStorageDirectory(), application.packageName)
        lateinit var transfers: Transfers
        val link = Link(
            Identity(key.certificate as X509Certificate, key.privateKey),
            PhoneName(resolver)::current,
            PcFile(SafeFile(File(application.noBackupFilesDir, PCS_FILE))),
            CoreSockets(LocalSockets(network, wifi)),
            Clock(SystemClock::elapsedRealtime),
            TransferHandler { transfers },
            trace = { step, error -> log.failed(step.name, error) },
            controlled = shared.controlled,
            clipboard = shared.clipboard,
            phone = shared.phone,
            pcs = shared.pcs,
            steered = shared.steered,
            mirror = shared.mirror,
            content = shared.content
        )
        transfers = Transfers(scope, link.known, link.filesOn, link::send, folder)
        return Created(link, transfers)
    }

    private companion object {
        const val CREATING = "CREATE"
        const val PCS_FILE = "pcs.json"
        const val MAX_ATTEMPTS = 3
        const val RETRY_DELAY = 1_000L
    }
}
