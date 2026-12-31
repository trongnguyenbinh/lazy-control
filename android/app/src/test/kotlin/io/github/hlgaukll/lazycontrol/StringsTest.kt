package io.github.hlgaukll.lazycontrol

import java.io.File
import javax.xml.parsers.DocumentBuilderFactory
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test
import org.w3c.dom.Element

class StringsTest {
    private fun texts(folder: String): Map<String, String> {
        val root = DocumentBuilderFactory.newInstance().newDocumentBuilder().parse(File("src/main/res/$folder/strings.xml")).documentElement
        return (0 until root.childNodes.length).mapNotNull { root.childNodes.item(it) as? Element }
            .filter { it.getAttribute("translatable") != "false" }.associate { it.getAttribute("name") to it.textContent }
    }

    @Test
    fun `both languages have the same texts and places for values`() {
        val english = texts("values")
        val vietnamese = texts("values-vi")
        assertEquals(english.keys, vietnamese.keys)
        fun places(text: String?) = Regex("%[0-9]\\$[sd]").findAll(text.orEmpty()).map { it.value }.toSet()
        for (key in english.keys) assertEquals(places(english[key]), places(vietnamese[key]), key)
    }
}
