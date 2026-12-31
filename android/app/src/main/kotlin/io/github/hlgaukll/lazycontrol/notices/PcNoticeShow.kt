package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.pictures.HeldPictures
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine

class PcNoticeShow internal constructor(
    private val poster: NoticePoster, private val lock: ScreenLock, private val pictures: HeldPictures, private val clock: Clock
) {
    private class Moment(val pcs: Map<String, PcNotices>, val rules: PostingRules)

    private val plan = PostingPlan()
    private var freeAt = 0L

    suspend fun run(pcs: Flow<Map<String, PcNotices>>, mayPost: Flow<Boolean>, hidesText: Flow<Boolean>) {
        poster.clear()
        combine(pcs, mayPost, hidesText, lock.isLocked, pictures.view) { all, isAllowed, hides, isLocked, _ ->
            Moment(all, PostingRules(isAllowed, hides, isLocked))
        }.collectLatest(::follow)
    }

    fun swiped(key: String) = plan.swiped(key)

    private suspend fun follow(now: Moment) {
        val wanted = plan.wanted(now.pcs, now.rules, pictures.view.value.mapValues { it.value.keys })
        while (true) {
            val step = plan.next(wanted) ?: return
            if (step is PostingPlan.Step.Post) {
                delay(freeAt - clock.milliseconds())
                if (now.rules.hidesText && !now.rules.isCovered && lock.check()) return
            }
            carryOut(step)
            plan.done(step)
        }
    }

    private fun carryOut(step: PostingPlan.Step) {
        when (step) {
            is PostingPlan.Step.Cancel -> poster.cancel(step.key)
            is PostingPlan.Step.Post -> {
                freeAt = clock.milliseconds() + if (step.posting is Posting.Cover) COVER_INTERVAL else POST_INTERVAL
                poster.post(step.posting, step.isLoud, pictureFor(step.posting))
            }
        }
    }

    private fun pictureFor(posting: Posting): SmallPicture? {
        val icon = (posting as? Posting.Text)?.notice?.icon ?: return null
        val picture = pictures.view.value[posting.pcId]?.get(icon)
        if (picture == null) pictures.want(posting.pcId, icon)
        return picture
    }

    private companion object {
        const val POST_INTERVAL = 250L
        const val COVER_INTERVAL = 1_000L
    }
}
