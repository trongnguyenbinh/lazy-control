package io.github.hlgaukll.lazycontrol.share

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class SharedFilesTest {
    private val none = emptyList<String>()

    @Test
    fun `a text with a preview picture is a text`() {
        assertEquals(none, sharedFiles(streams = none, hasText = true) { listOf("preview") })
    }

    @Test
    fun `files win over a text`() {
        assertEquals(listOf("file"), sharedFiles(listOf("file"), hasText = true) { listOf("preview") })
    }

    @Test
    fun `without files and text the clip counts`() {
        assertEquals(listOf("clip"), sharedFiles(streams = none, hasText = false) { listOf("clip") })
        assertEquals(listOf("file"), sharedFiles(listOf("file"), hasText = false) { listOf("clip") })
    }
}
