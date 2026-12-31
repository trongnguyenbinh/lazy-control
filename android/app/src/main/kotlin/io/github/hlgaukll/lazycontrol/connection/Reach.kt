package io.github.hlgaukll.lazycontrol.connection

import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.withTimeoutOrNull

suspend fun Flow<DeskView>.reaches(pcId: String, limit: Long): Boolean =
    withTimeoutOrNull(limit) { first { pcId in it.receivers } } != null
