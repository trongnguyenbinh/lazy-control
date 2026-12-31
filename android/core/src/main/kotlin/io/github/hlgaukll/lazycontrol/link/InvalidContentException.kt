package io.github.hlgaukll.lazycontrol.link

import java.io.IOException

class InvalidContentException(reason: String) : IOException(reason)

internal fun refuse(reason: String): Nothing = throw InvalidContentException(reason)
