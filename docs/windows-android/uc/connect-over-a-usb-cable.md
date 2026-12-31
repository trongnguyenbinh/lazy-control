---
nghiep_vu: connect-over-a-usb-cable
domain: android
summary: Connect an Android device to a PC over the network that USB tethering makes, where the Wi-Fi keeps devices apart
services:
  - repo: Lazy-Control
    classes: [LocalNetwork, Tethers, SettledTethers, Networks, DialRoute, Origins, InterfaceFacts, LocalSockets, LocalServerSocket, CoreSockets, MulticastPort, NearbyList, ConnectModel, CableCard, NetworkAdapter, CableWatch, WindowsAdapters]
api: []
db: { tables: [], status: [] }
related: [control-android-over-the-network, share-clipboard-with-a-phone]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: connect over a USB cable

This describes the code of the Android app, and of the Windows app for a disabled adapter. In the first trial, on a PC managed by an organisation, Windows recognised the adapter but it was disabled, so nothing connected. No other trial was made; see part X of the [hardware test](../hardware-test.md). The messages are those of the
[contract](../../../protocol/pc-link.md), which did not change. "Device" means an Android phone or tablet.

## Purpose

Use Lazy Control where the Wi-Fi keeps devices apart, such as a guest network, or where there is no Wi-Fi.

## Actors

- User: has the PC and the device.
- PC: a Windows PC with Lazy Control.

## Preconditions

- The device offers USB tethering. Not every tablet does, and a mobile operator or an administrator can block it.
- The cable carries data, not only power.
- The USB network adapter that Windows makes for the device is enabled. A PC managed by an organisation can block it; then the user asks the administrator.
- On the PC, connections over the network are on. When the Windows Firewall rule of the app is needed, it covers private networks only, so the network of the cable has to be private too.

## Main flow

1. The user connects the device to the PC with the cable.
2. On *Connect*, the card *Connect with a USB cable* says what to do. *Open network settings* opens the network page of Android.
3. The user turns on USB tethering there. The app never turns it on itself and needs no USB debugging.
4. Within about 3 s the app finds the new network and announces itself on it.
5. The PC and the device find each other, and pairing, files, control and clipboard work as over Wi-Fi.

The card is shown while the device has no usable network, or while no PC is heard and none is connected. A paired PC that is heard counts too.

## Other flows

**Own hotspot.** A PC in the Wi-Fi hotspot of the device is found the same way. An interface named `wlan` counts only after Android has not listed it as a Wi-Fi network for 3 s, so a hotspot with that name can take about 6 s.

**Wi-Fi and cable together.** The app announces, hears and listens on both. When it hears the same PC on both, it uses the address on the cable until the PC has been silent there for 10 s. Then it goes back to the address on Wi-Fi, if it still hears the PC there. A session that already runs over Wi-Fi stays there until it ends.

**Type the address.** While a cable or the hotspot is in use, *Connect* shows the address of the device there. It can be typed on the PC under `Or type its address`.

**The cable is pulled out.** The session ends when nothing was heard for 15 s, or 1 s during control. The app then tries the other addresses of the PC.

## Error paths

| Case | What happens |
|---|---|
| The device has no USB tethering | The card says that not every tablet offers it |
| Android has no network page to open | The app opens the main page of the settings |
| The adapter is disabled in Windows | While the window is open, the Windows app looks every 3 s. *Devices*, tab *Position and devices*, says that a USB network adapter is disabled and, for a PC managed by an organisation, to ask its administrator. The message goes away after the adapter is enabled or unplugged |
| A managed PC blocks the adapter in another way, such as not installing its driver | The Windows app does not see a disabled adapter and says nothing. The user asks the administrator |
| Windows treats the new network as public | The firewall can block the device. The card says to set the network to private |
| A VPN on the device takes all its traffic | The device may not reach the PC by itself. The PC can still connect to the device: type the address that *Connect* shows on the PC and pair from there. An attempt of the device to connect can go into the VPN. The certificate still protects the content: the device sends a paired PC no message before its certificate matches, and a new pairing needs the same digits on both sides |
| The interface has a name the app does not know | The app does not use it. Step 371 of the hardware test finds this |

## Rules

- An interface counts only when all of this holds: its name is one that Android uses for USB tethering or a hotspot, it is up, it takes multicast, it is neither loopback nor point-to-point, it has a private IPv4 address
  (`10.0.0.0/8`, `172.16.0.0/12` or `192.168.0.0/16`) with a prefix of 8 to 30, and Android does not list it as another network, such as Wi-Fi, mobile or VPN.
- The app dials an address in the network of the cable from its own address there, and every other address through Wi-Fi or Ethernet. Without those it does not dial, so nothing goes out over the mobile network.
- An announcement from the network of the cable or hotspot always counts. While Wi-Fi or Ethernet is in use, one from its network counts too, and one from any other private IPv4 address, because some Wi-Fi networks hand out a prefix of 32 and a PC can be in another
  subnet of the same segment. An address in the subnet of another network that Android lists, such as mobile or VPN, does not count. A VPN whose own prefix is 32 shows no subnet, so addresses behind it cannot be told apart. When neither is left, the app closes the socket for announcements within about 3 s.
- The app looks for the interface at each announcement, every 3 s, and before it dials.
- The Windows app only reads the state of the adapter. It never enables it, changes no setting and offers no way around a block. It does not know who or what disabled the adapter, so it names no reason.
- The Windows app recognises the adapter by the USB class in its hardware and compatible IDs (Remote NDIS or NCM), not by its name. A dock or a USB network card of the class NCM looks the same, so the message speaks of a USB network adapter and not of a certain device.

USB tethering shares the internet connection of the device with the PC. Windows may then use the mobile data of the device.

## Sources

| Fact | Source |
|---|---|
| Android 15 has the capability `NET_CAPABILITY_LOCAL_NETWORK` for networks of USB tethering and hotspots. Tethering registers such a network only where a feature flag is on, otherwise it adds the interface to the local network of `netd`, which no app sees as a `Network` | [NetworkCapabilities](https://developer.android.com/reference/android/net/NetworkCapabilities#NET_CAPABILITY_LOCAL_NETWORK), `IpServer.java` in [Connectivity](https://android.googlesource.com/platform/packages/modules/Connectivity/+/refs/heads/main/Tethering/src/android/net/ip/IpServer.java) |
| Apps see network interfaces that have an IP address | [Identifiers](https://developer.android.com/training/articles/user-data-ids) |
| The default names for USB and Wi-Fi tethering are `usb`, `rndis`, `wlan`, `softap`, `ap_br_wlan` and `ap_br_softap` with a digit. Makers can change them. `ncm`, `ap` and `swlan` were added by us and are not in this list | [config.xml](https://android.googlesource.com/platform/packages/modules/Connectivity/+/refs/heads/main/Tethering/res/values/config.xml) of Tethering |
| The broadcast `TETHER_STATE_CHANGED` is not public. `TetheringManager.registerTetheringEventCallback` is public from Android 16 on. The app looks every 3 s instead, which works from Android 10 on | [TetheringManager.java](https://android.googlesource.com/platform/packages/modules/Connectivity/+/refs/heads/main/Tethering/common/TetheringLib/src/android/net/TetheringManager.java), `api-versions.xml` of platform 37.0 |
| No public intent opens the tethering page. `ACTION_WIRELESS_SETTINGS` is public | [Settings](https://developer.android.com/reference/android/provider/Settings#ACTION_WIRELESS_SETTINGS) |
| A socket without a chosen network reaches the local network before the default network. The source address does not choose the way. A VPN that apps may not bypass comes before both. Accepted connections are marked with the network they came in on, which the rule of the VPN leaves out | [RouteController.cpp](https://android.googlesource.com/platform/system/netd/+/refs/heads/main/server/RouteController.cpp) and `RouteController.h` of `netd`, `init.rc` of Android (`tcp_fwmark_accept`) |
| Windows reports a disabled device with the problem code 22. `CM_Get_DevNode_Status` returns it. On a PC with Windows 11 the list of adapters with their codes was read without administrator rights | [CM_PROB_DISABLED](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/cm-prob-disabled), [CM_Get_DevNode_Status](https://learn.microsoft.com/en-us/windows/win32/api/cfgmgr32/nf-cfgmgr32-cm_get_devnode_status) |
| The drivers of Windows for these adapters match `USB\Class_E0&SubClass_01&Prot_03`, `USB\Class_EF&SubClass_04&Prot_01`, `USB\MS_COMP_RNDIS&MS_SUBCOMP_5162001`, `USB\Class_02&SubClass_0d&Prot_00` and `USB\MS_COMP_WINNCM`. The app compares the beginnings of these identifiers | `wceisvista.inf`, `rndiscmp.inf` and `usbncm.inf` in `C:\Windows\INF` of Windows 11 |

## Not checked

- A connection over the cable was not reached on any device. The routing was read in the source of Android, not measured.
- The names of the interfaces on real devices.
- Whether Windows makes the new network private or public, and whether its driver for the device passes multicast.
- Behaviour with a VPN on the device.
- The message about a disabled adapter with a real adapter, and the IDs that real devices show in Windows.
- A PC that is not managed.
