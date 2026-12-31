package io.github.hlgaukll.lazycontrol

import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs

class Shared(
    val controlled: ControlledDevice,
    val clipboard: SharedClipboard,
    val phone: ManagedPhone,
    val pcs: ManagedPcs,
    val steered: SteeredPcs,
    val mirror: Mirror,
    val content: PhoneContent
)
