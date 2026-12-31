package io.github.hlgaukll.lazycontrol.notices

import android.content.Intent
import android.content.pm.PackageManager
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

data class InstalledApp(val id: String, val name: String) {
    override fun toString() = "InstalledApp"
}

class InstalledApps(
    private val packages: PackageManager, private val ownPackage: String, private val facts: AppFacts, private val posting: PostingApps
) {
    suspend fun list(): List<InstalledApp> = withContext(Dispatchers.IO) {
        val withIcon = packages.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0)
            .map { it.activityInfo.packageName }
        (withIcon + posting.ids).distinct().filter { it != ownPackage }.map { InstalledApp(it, facts.nameOf(it)) }
    }
}
