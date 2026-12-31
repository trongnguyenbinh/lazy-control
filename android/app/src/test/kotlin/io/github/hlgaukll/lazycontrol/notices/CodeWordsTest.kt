package io.github.hlgaukll.lazycontrol.notices

import java.io.File
import javax.xml.parsers.DocumentBuilderFactory
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.w3c.dom.Element

class CodeWordsTest {
    private val finder = CodeFinder(wordsIn("values") + wordsIn("values-vi"))

    private fun wordsIn(folder: String): List<String> {
        val document = DocumentBuilderFactory.newInstance().newDocumentBuilder().parse(File("src/main/res/$folder/strings.xml"))
        val arrays = document.getElementsByTagName("string-array")
        val words = (0 until arrays.length).map { arrays.item(it) as Element }.single { it.getAttribute("name") == "code_words" }
        val items = words.getElementsByTagName("item")
        return (0 until items.length).map { items.item(it).textContent }
    }

    @Test
    fun `usual sentences with a code are held back in both languages`() {
        listOf(
            "Use 123456 to sign in", "123456 is your authentication number", "Enter 123456 to confirm your login", "Verifying 123456",
            "Your verified number 123456", "OTP123456", "code123456", "Your security code is 12-34-56", "Your code is ab12cd",
            "123456 is your one-time password", "Log in with 123456", "Logging in: 123456", "Your 2FA number: 123456", "Two-step number 123456",
            "Authorize the payment with 123456", "Your PIN: 1234", "Reset your password: 123456", "Your access token is 123456",
            "D\u00F9ng 123456 \u0111\u1EC3 \u0111\u0103ng nh\u1EADp", "Dung 123456 de dang nhap", "M\u00E3 x\u00E1c th\u1EF1c: 12-34-56", "Ma xac thuc: 12 34 56",
            "Nh\u1EADp 123456 \u0111\u1EC3 x\u00E1c nh\u1EADn", "Nhap 123456 de xac nhan", "123456 \u0111\u1EC3 x\u00E1c minh", "123456 de xac minh",
            "M\u1EADt kh\u1EA9u m\u1ED9t l\u1EA7n 123456", "Mat khau mot lan 123456", "M\u00C3123456", "Ma123456", "M\u00E3 ab12cd",
            "S\u1ED1 b\u1EA3o m\u1EADt 123456", "So bao mat 123456", "\u0110\u0103ng k\u00FD: 123456", "Dang ky: 123456",
            "K\u00EDch ho\u1EA1t b\u1EB1ng 123456", "Kich hoat bang 123456", "Kh\u00F4i ph\u1EE5c t\u00E0i kho\u1EA3n: 123456", "Khoi phuc tai khoan: 123456",
            "\u0110\u1EB7t l\u1EA1i: 123456", "Dat lai: 123456"
        ).forEach { assertTrue(finder.hasCode(it), it) }
    }

    @Test
    fun `usual messages without a code go out`() {
        listOf(
            "Lunch at 12:30?", "The train at 1400 is late", "Order 48291377 has shipped", "See you in 2027", "H\u1EB9n g\u1EB7p l\u00FAc 1400",
            "Please confirm the meeting", "New login"
        ).forEach { assertFalse(finder.hasCode(it), it) }
    }
}
