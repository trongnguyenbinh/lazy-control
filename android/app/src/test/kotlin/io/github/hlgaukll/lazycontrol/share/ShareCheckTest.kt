package io.github.hlgaukll.lazycontrol.share

import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class ShareCheckTest {
    private val check = ShareCheck.against(listOf("own.provider;own.second", null))

    @Test
    fun `content of other apps is taken`() {
        assertTrue(check.accepts("content", "media"))
        assertTrue(check.accepts("content", "10@media"))
        assertTrue(check.accepts("content", "not.own.provider"))
    }

    @Test
    fun `other addresses are refused`() {
        for (scheme in listOf("file", "http", "android.resource", "CONTENT", "", null)) assertFalse(check.accepts(scheme, "media"), "$scheme")
        assertFalse(check.accepts("content", null))
        assertFalse(check.accepts("content", ""))
    }

    @Test
    fun `own providers are refused`() {
        for (own in listOf("own.provider", "own.second", "0@own.provider", "OWN.Provider")) assertFalse(check.accepts("content", own), own)
    }
}
