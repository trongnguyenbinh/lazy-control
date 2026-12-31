package io.github.hlgaukll.lazycontrol.connection

import io.github.hlgaukll.lazycontrol.link.ConnectedPc
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.merge
import kotlinx.coroutines.flow.scan

internal fun pcsToPairAgain(changed: Flow<String>, connected: StateFlow<List<ConnectedPc>>): Flow<Set<String>> =
    merge(changed.map(::setOf), connected.map { emptySet() }).scan(emptySet()) { ids, more ->
        ids + more - connected.value.map { it.id }.toSet()
    }
