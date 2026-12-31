package io.github.hlgaukll.lazycontrol.pages

import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.TransferItem

private const val NO_NAME = "?"

internal fun rowsOf(items: List<TransferItem>, pcs: List<PairedPc>): List<TransferRow> =
    items.sortedByDescending { it.number }.map { TransferRow(it, nameOf(it.pcId, pcs)) }

internal fun receiversOf(ids: Set<String>, pcs: List<PairedPc>): List<Receiver> =
    pcs.filter { it.id in ids }.map { Receiver(it.id, it.name) }

internal fun nameOf(pcId: String, pcs: List<PairedPc>): String = pcs.find { it.id == pcId }?.name ?: NO_NAME
