package io.github.hlgaukll.lazycontrol.playing

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class PlayerFactsTest {
    @Test
    fun `only a player that plays, loads or pauses counts`() {
        val expected = mapOf(
            null to PlayerMotion.NONE, 0 to PlayerMotion.NONE, 1 to PlayerMotion.NONE, 2 to PlayerMotion.PAUSED, 3 to PlayerMotion.PLAYING,
            4 to PlayerMotion.PLAYING, 6 to PlayerMotion.WAITING, 7 to PlayerMotion.NONE, 10 to PlayerMotion.WAITING
        )
        expected.forEach { (state, motion) -> assertEquals(motion, motionOf(state), "$state") }
    }

    @Test
    fun `the actions come from what the player offers`() {
        assertEquals(emptySet<PlayerAction>(), actionsOf(0))
        assertEquals(setOf(PlayerAction.PLAY, PlayerAction.PAUSE), actionsOf(512))
        assertEquals(setOf(PlayerAction.PAUSE, PlayerAction.PREVIOUS, PlayerAction.NEXT, PlayerAction.SEEK), actionsOf(2 + 16 + 32 + 256))
        assertEquals(setOf(PlayerAction.PLAY), actionsOf(4 + 1 + 8 + 64))
    }
}
