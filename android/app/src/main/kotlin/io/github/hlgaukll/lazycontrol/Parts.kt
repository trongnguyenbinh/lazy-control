package io.github.hlgaukll.lazycontrol

import android.app.Application
import android.content.Context
import android.content.pm.PackageManager
import android.net.ConnectivityManager
import android.net.wifi.WifiManager
import android.os.PowerManager
import android.os.SystemClock
import android.os.UserManager
import io.github.hlgaukll.lazycontrol.background.AppVisibility
import io.github.hlgaukll.lazycontrol.background.AwakeLocks
import io.github.hlgaukll.lazycontrol.background.QuickRadio
import io.github.hlgaukll.lazycontrol.background.ServiceStarter
import io.github.hlgaukll.lazycontrol.background.Upkeep
import io.github.hlgaukll.lazycontrol.clip.ClipKeeper
import io.github.hlgaukll.lazycontrol.clip.ClipReader
import io.github.hlgaukll.lazycontrol.clip.ClipSending
import io.github.hlgaukll.lazycontrol.clip.PictureShelf
import io.github.hlgaukll.lazycontrol.clip.SystemClipboard
import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.connection.TransferDesk
import io.github.hlgaukll.lazycontrol.identity.PhoneName
import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.look.ContentAccess
import io.github.hlgaukll.lazycontrol.look.LookNotice
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import io.github.hlgaukll.lazycontrol.look.PhotoPermission
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.network.LocalNetwork
import io.github.hlgaukll.lazycontrol.notices.AppFacts
import io.github.hlgaukll.lazycontrol.notices.InstalledApps
import io.github.hlgaukll.lazycontrol.notices.NoticeAccess
import io.github.hlgaukll.lazycontrol.notices.NoticeAnswers
import io.github.hlgaukll.lazycontrol.notices.NoticeFeed
import io.github.hlgaukll.lazycontrol.notices.NoticePoster
import io.github.hlgaukll.lazycontrol.notices.NoticeReader
import io.github.hlgaukll.lazycontrol.notices.PcNoticeShow
import io.github.hlgaukll.lazycontrol.notices.PostingApps
import io.github.hlgaukll.lazycontrol.notices.ScreenLock
import io.github.hlgaukll.lazycontrol.notices.codeWordsOf
import io.github.hlgaukll.lazycontrol.pages.clipboard.SendClipboardModel
import io.github.hlgaukll.lazycontrol.pages.connect.ConnectModel
import io.github.hlgaukll.lazycontrol.pages.control.ControlModel
import io.github.hlgaukll.lazycontrol.pages.files.FilesModel
import io.github.hlgaukll.lazycontrol.pages.general.GeneralModel
import io.github.hlgaukll.lazycontrol.pages.home.HomeModel
import io.github.hlgaukll.lazycontrol.pages.home.PlayersModel
import io.github.hlgaukll.lazycontrol.pages.notices.AppsModel
import io.github.hlgaukll.lazycontrol.pages.notices.MirrorModel
import io.github.hlgaukll.lazycontrol.pages.notices.NoticesModel
import io.github.hlgaukll.lazycontrol.pages.photos.PhotosModel
import io.github.hlgaukll.lazycontrol.pages.remote.RemoteModel
import io.github.hlgaukll.lazycontrol.pages.share.ShareModel
import io.github.hlgaukll.lazycontrol.playing.PlayerWatch
import io.github.hlgaukll.lazycontrol.remote.ChoiceGuard
import io.github.hlgaukll.lazycontrol.remote.LockWatch
import io.github.hlgaukll.lazycontrol.remote.RemoteControl
import io.github.hlgaukll.lazycontrol.remote.TelexSetting
import io.github.hlgaukll.lazycontrol.ring.BatteryWatch
import io.github.hlgaukll.lazycontrol.ring.Ringer
import io.github.hlgaukll.lazycontrol.share.ShareCheck
import io.github.hlgaukll.lazycontrol.share.SharedContent
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import io.github.hlgaukll.lazycontrol.storage.ChoicesFile
import io.github.hlgaukll.lazycontrol.storage.SafeFile
import io.github.hlgaukll.lazycontrol.storage.Settings
import java.io.File
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch

class Parts(application: Application, private val visibility: AppVisibility, private val pictures: PictureShelf) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val clock = Clock(SystemClock::elapsedRealtime)
    private val wifi = application.getSystemService(WifiManager::class.java)
    private val network = LocalNetwork(application.getSystemService(ConnectivityManager::class.java), clock)
    val settings = Settings(ChoicesFile(SafeFile(File(application.noBackupFilesDir, SETTINGS_FILE))))
    val messages = Messages()
    private val preferences = Preferences(scope, settings, messages)
    val telex = TelexSetting(scope, settings.choices) { application.resources.getBoolean(R.bool.is_vietnamese) }
    val remote = RemoteControl(scope, preferences, telex.isOn)
    private val ringer = Ringer(scope, application, { upkeep.isServiceRunning }, { phone })
    private val lock = LockWatch(application) { }
    private val keeper = ClipKeeper(scope, SystemClipboard(scope, application, pictures) { lock.isLocked }) { link.sendsClipboard(it) }
    private val clipboard = SharedClipboard(clock, keeper)
    val phone: ManagedPhone = ManagedPhone(ringer, clock)
    val access = NoticeAccess(application)
    private val appFacts = AppFacts(application.packageManager)
    private val players = PlayerWatch(application, access.component, appFacts)
    private val mirror = Mirror(clock, NoticeAnswers(application, access), players, codeWordsOf(application))
    private val postingApps = PostingApps()
    val feed = NoticeFeed(scope, access, mirror.noticeSource, NoticeReader(application.packageName, appFacts), postingApps)
    private val screenLock = ScreenLock(application)
    val pcNotices = PcNoticeShow(NoticePoster(application), screenLock, mirror.pictures, clock)
    val lookNotice = LookNotice(application)
    private val photoPermission = PhotoPermission(application)
    private val userManager = application.getSystemService(UserManager::class.java)
    private val content = PhoneContent(clock, HAS_PHOTOS, ::contentAccess, lookNotice)
    private val pcs = ManagedPcs(clock)
    private val steered = SteeredPcs(clock, remote.device)
    private val core = Core(application, scope, network, wifi, Shared(remote.device, clipboard, phone, pcs, steered, mirror, content))
    private val link: PhoneLink = core.link
    val desk: TransferDesk = core.desk
    val upkeep: Upkeep = Upkeep(
        scope,
        ServiceStarter(application),
        AwakeLocks(application.getSystemService(PowerManager::class.java), wifi),
        visibility.isVisible,
        combine(settings.choices, link.hasFailed) { choices, hasFailed -> choices.isStayingConnected && !hasFailed },
        desk.view.map { it.work },
        remote.isControlled,
        combine(phone.ringing, pcs.view) { ringing, views -> ringing != null || views.values.any { it.ownCountdown != null } },
        content.lookers.map { it.isNotEmpty() },
        content.isAnswering
    )
    val sending = Sending(application.contentResolver, upkeep, desk, messages)
    val clips = ClipSending(scope, link, clipboard)
    private val battery = BatteryWatch(application, phone)
    private val reader = ClipReader(application) { shareCheck }
    val home = HomeModel(scope, link, desk, preferences, pcs, phone, keeper)
    val connect = ConnectModel(scope, link, preferences, network.isThere, network.tetherAddresses, messages)
    val files = FilesModel(scope, link, desk, preferences, upkeep, sending, ChoiceGuard(scope, remote.view), messages)
    val control = ControlModel(scope, link, preferences, remote, telex.isOn, messages)
    val mirroring = MirrorModel(scope, link, preferences, access.listener.map { it != null }, access.isSupported, access::check, messages)
    val photos = PhotosModel(scope, link, preferences, content, ::contentAccess, remote.isControlled, messages)
    val apps = AppsModel(scope, preferences, InstalledApps(application.packageManager, application.packageName, appFacts, postingApps)::list)
    val notices = NoticesModel(scope, link, mirror, preferences)
    val playing = PlayersModel(scope, mirror)
    val steering = RemoteModel(scope, link, steered, preferences, clock)
    val general = GeneralModel(scope, preferences, PhoneName(application.contentResolver)::current, versionOf(application))
    val shareCheck: ShareCheck by lazy { ShareCheck.against(ownAuthorities(application)) }

    fun start() {
        lookNotice.prepare(photos::check)
        val radio = QuickRadio(wifi)
        scope.launch { steered.view.map { it.controlledId != null }.distinctUntilChanged().collect(radio::setOn) }
        network.watch()
        upkeep.run()
        scope.launch { settings.choices.collect { link.setFiles(it.isFilesOn) } }
        scope.launch { link.runWhile(upkeep.situation.map { it.needsLink }) }
        scope.launch { link.loadedPcs.collect { known -> pictures.keepOnlyFrom(known.filter { it.sendsClipboard }.map { it.id }.toSet()) } }
        scope.launch { phone.isWatched.collectLatest { if (it) battery.run() } }
        scope.launch { pcs.interruptedCountdowns.collect { messages.tell(R.string.countdown_interrupted) } }
        sendNotices()
        showNotices()
        watchContent()
    }

    private fun contentAccess() =
        ContentAccess(photoPermission.current(), lookNotice.canShow, isLocked = screenLock.check(), wasUnlocked = userManager.isUserUnlocked)

    private fun watchContent() {
        scope.launch { combine(visibility.isVisible, screenLock.isLocked) { _, _ -> }.collect { photos.check() } }
    }

    private fun sendNotices() {
        val choices = settings.choices.map { it.notices }
        val hidden = choices.map { it.hiddenApps.keys }
        scope.launch {
            hidden.collect {
                mirror.noticeSource.setHidden(it)
                mirror.playerSource.setHidden(it)
            }
        }
        scope.launch { combine(feed.isQuiet, choices) { isQuiet, chosen -> isQuiet && chosen.followsDoNotDisturb }.collect(mirror.noticeSource::setQuietTime) }
        scope.launch {
            feed.run(combine(link.loadedPcs, choices) { known, chosen -> chosen.hasCheckedApps && known.any { it.mirror.getsNotices } })
        }
        scope.launch {
            players.run(mirror.playerSource, combine(access.listener, choices) { listener, chosen -> listener != null && chosen.hasCheckedApps }, hidden)
        }
    }

    private fun showNotices() {
        val choices = settings.choices.map { it.notices }
        val mayPost = combine(visibility.isVisible, upkeep.isServiceRunning) { isVisible, isRunning -> isVisible || isRunning }
        screenLock.start()
        scope.launch { visibility.isVisible.collect { if (it) screenLock.userIsHere() } }
        scope.launch { combine(visibility.isVisible, choices) { isVisible, chosen -> isVisible && chosen.showsPlayers }.collect(mirror::showPlayers) }
        scope.launch { mirror.noticeViewer.floods.collect { messages.tell(R.string.notices_flood_short) } }
        scope.launch { pcNotices.run(mirror.noticeViewer.view, mayPost, choices.map { it.hidesTextWhileLocked }) }
    }

    fun languageChanged() {
        telex.languageChanged()
        ringer.languageChanged()
        lookNotice.languageChanged()
    }

    fun shareModel(content: SharedContent) = ShareModel(content, link, desk, sending, clips)

    fun sendClipboardModel() = SendClipboardModel(clips, reader, remote.view)

    private fun ownAuthorities(context: Context): List<String?> =
        context.packageManager.getPackageInfo(context.packageName, PackageManager.GET_PROVIDERS).providers.orEmpty().map { it.authority }

    private fun versionOf(context: Context): String = context.packageManager.getPackageInfo(context.packageName, 0).versionName.orEmpty()

    private companion object {
        const val SETTINGS_FILE = "settings.json"
        const val HAS_PHOTOS = false
    }
}
