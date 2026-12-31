package io.github.hlgaukll.lazycontrol.link

import java.io.IOException

internal class NotConnectedException : IOException("The other side is not connected and is dialled.")

internal class SessionStoppedException : IOException("This device ended the session.")

internal class SessionReplacedException : IOException("A newer session took the place of this one.")

open class SilenceException(val milliseconds: Long) : IOException("Nothing was heard for $milliseconds ms.")

internal class SilenceAfterSleepException(milliseconds: Long) : SilenceException(milliseconds)
