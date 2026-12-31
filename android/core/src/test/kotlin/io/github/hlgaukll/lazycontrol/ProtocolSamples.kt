package io.github.hlgaukll.lazycontrol

import java.io.File
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive

object ProtocolSamples {
    private val root = Json.parseToJsonElement(File(System.getProperty("protocolSamples")).readText()).jsonObject

    val messages = objects("messages")
    val invalid = objects("invalid")
    val pairing = objects("pairing")
    val phoneMessages = objects("phoneMessages")
    val phoneInvalid = objects("phoneInvalid")
    val remoteMessages = objects("remoteMessages")
    val mirrorMessages = objects("noticeMessages") + objects("playingMessages")
    val mirrorInvalid = objects("noticeInvalid") + objects("playingInvalid")
    val remoteTyping = objects("remoteTyping")
    val contentMessages = objects("contentMessages")
    val contentInvalid = objects("contentInvalid")
    val contentLimits = objects("contentLimits")
    val contentLooks = objects("contentLooks")
    val contentLookOrder = objects("contentLookOrder")
    val acceptedContent = contents("accepted")
    val refusedContent = contents("refused")
    val allowedPaths = paths("allowed")
    val refusedPaths = paths("refused")

    fun message(name: String): ByteArray = (messages + phoneMessages + mirrorMessages).single { it.text("name") == name }.text("message").hexToByteArray()

    private fun objects(name: String) = root.getValue(name).jsonArray.map { it.jsonObject }

    private fun contents(name: String) = root.getValue("clipboard").jsonObject.getValue(name).jsonArray.map { it.jsonObject }

    private fun paths(name: String) = root.getValue("paths").jsonObject.getValue(name).jsonArray.map { it.jsonPrimitive.content }
}

fun JsonObject.text(name: String): String = getValue(name).jsonPrimitive.content
