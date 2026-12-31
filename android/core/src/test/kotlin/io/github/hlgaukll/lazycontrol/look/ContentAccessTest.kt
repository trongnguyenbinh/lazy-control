package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.ContentRights
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class ContentAccessTest {
    private val all = ContentAccess(PhotoAccess.ALL, canShowNotice = true, isLocked = false, wasUnlocked = true)
    private val allowed = ContentRights(seesPhotos = true)

    @Test
    fun `photos are off until allowed, and off while stopped`() {
        assertEquals(AreaState.OFF, all.photosFor(ContentRights()))
        assertEquals(AreaState.OFF, all.photosFor(ContentRights(whileLocked = true)))
        assertEquals(AreaState.READY, all.photosFor(allowed))
        assertEquals(AreaState.OFF, all.photosFor(allowed.copy(isStopped = true)))
    }

    @Test
    fun `without the access of Android or the notification the access is missing`() {
        assertEquals(AreaState.MISSING, all.copy(photos = PhotoAccess.NONE).photosFor(allowed))
        assertEquals(AreaState.MISSING, all.copy(canShowNotice = false).photosFor(allowed))
        assertEquals(AreaState.SOME, all.copy(photos = PhotoAccess.SOME).photosFor(allowed))
    }

    @Test
    fun `a locked phone gives nothing unless its user allows it, and never before the first unlocking`() {
        val locked = all.copy(isLocked = true)
        assertEquals(AreaState.LOCKED, locked.photosFor(allowed))
        assertEquals(AreaState.READY, locked.photosFor(allowed.copy(whileLocked = true)))
        assertEquals(AreaState.SOME, locked.copy(photos = PhotoAccess.SOME).photosFor(allowed.copy(whileLocked = true)))
        assertEquals(AreaState.LOCKED, all.copy(wasUnlocked = false).photosFor(allowed.copy(whileLocked = true)))
    }

    @Test
    fun `when several states fit, the first one counts`() {
        val nothing = ContentAccess()
        assertEquals(AreaState.OFF, nothing.photosFor(allowed.copy(isStopped = true)))
        assertEquals(AreaState.MISSING, nothing.photosFor(allowed))
        assertEquals(AreaState.LOCKED, all.copy(photos = PhotoAccess.SOME, isLocked = true).photosFor(allowed))
    }

    @Test
    fun `an area is open while it is locked or usable`() {
        assertEquals(setOf(AreaState.LOCKED, AreaState.SOME, AreaState.READY), AreaState.entries.filter { it.isOpen }.toSet())
    }

    @Test
    fun `what Android gave is all, a part or nothing`() {
        fun access(images: Boolean, videos: Boolean, chosen: Boolean) = PhotoAccess.of(images, videos, chosen)
        assertEquals(PhotoAccess.ALL, access(images = true, videos = true, chosen = false))
        assertEquals(PhotoAccess.ALL, access(images = true, videos = true, chosen = true))
        assertEquals(PhotoAccess.SOME, access(images = false, videos = false, chosen = true))
        assertEquals(PhotoAccess.SOME, access(images = true, videos = false, chosen = false))
        assertEquals(PhotoAccess.SOME, access(images = false, videos = true, chosen = false))
        assertEquals(PhotoAccess.NONE, access(images = false, videos = false, chosen = false))
    }
}
