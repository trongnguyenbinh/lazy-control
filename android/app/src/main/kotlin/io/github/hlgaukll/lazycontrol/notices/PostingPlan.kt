package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.pictures.PictureName

internal class PostingPlan {
    sealed interface Step {
        data class Cancel(val key: String) : Step

        data class Post(val posting: Posting, val isLoud: Boolean) : Step
    }

    private val posted = LinkedHashMap<String, Posting>()
    private val heard = HashMap<String, Notice>()
    private val swiped = HashMap<String, Notice>()

    fun wanted(pcs: Map<String, PcNotices>, rules: PostingRules, icons: Map<String, Set<PictureName>>): List<Posting> {
        val current = pcs.filterValues { it.isCurrent && it.notices.isNotEmpty() }
        val all = current.flatMap { (pcId, pc) -> pc.notices.map { textOf(pcId, pc.pcName, it, icons[pcId].orEmpty(), rules.hidesText) } }
        forgetGone(all)
        if (rules.isCovered) remember(all)
        if (!rules.mayPost) return emptyList()
        if (rules.isCovered) {
            return current.map { (pcId, pc) -> Posting.Cover(pcId, pc.pcName, pc.notices.size, pc.notices.map { it.notice.app }.distinct()) }
        }
        val newest = all.sortedByDescending { it.notice.time }.take(MAX_SHOWN)
        remember(all - newest.toSet())
        val shown = newest.filter { swiped[it.key] != it.notice }.reversed()
        val summaries = shown.map { it.pcId }.distinct().map { Posting.Summary(it, current.getValue(it).pcName, current.getValue(it).notices.size) }
        return shown + summaries
    }

    fun next(wanted: List<Posting>): Step? {
        val keys = wanted.map { it.key }.toSet()
        posted.keys.find { it !in keys }?.let { return Step.Cancel(it) }
        val posting = wanted.find { posted[it.key] != it } ?: return null
        return Step.Post(posting, posting is Posting.Text && posting.isAnnounced && heard[posting.key] != posting.notice)
    }

    fun done(step: Step) {
        when (step) {
            is Step.Cancel -> posted.remove(step.key)
            is Step.Post -> {
                posted[step.posting.key] = step.posting
                if (step.posting is Posting.Text) heard[step.posting.key] = step.posting.notice
            }
        }
    }

    fun swiped(key: String) {
        (posted[key] as? Posting.Text)?.let { swiped[key] = it.notice }
    }

    private fun textOf(pcId: String, pcName: String, shown: ShownNotice, icons: Set<PictureName>, isSecret: Boolean) =
        Posting.Text(pcId, pcName, shown.notice, shown.isAnnounced, shown.notice.icon in icons, isSecret)

    private fun remember(texts: List<Posting.Text>) = texts.forEach { heard[it.key] = it.notice }

    private fun forgetGone(texts: List<Posting.Text>) {
        val keys = texts.map { it.key }.toSet()
        heard.keys.retainAll(keys)
        swiped.keys.retainAll(keys)
    }

    private companion object {
        const val MAX_SHOWN = 20
    }
}
