package io.github.hlgaukll.lazycontrol.notices

import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class CodeFinderTest {
    private val finder = CodeFinder(listOf("code", "OTP", "sign in", "m\u00E3", "x\u00E1c nh\u1EADn", "\u0111\u0103ng nh\u1EADp"))

    private fun assertFound(vararg texts: String) = texts.forEach { assertTrue(finder.hasCode(it), it) }

    @Test
    fun `a group of digits or capitals with a word for a code is found`() = assertFound(
        "Your code is 123456", "G-123456 is your Example code", "CODE: 1234", "Your code: AB12CD", "code 123 456", "OTP 12345678",
        "M\u00E3 c\u1EE7a b\u1EA1n l\u00E0 482913", "Ma cua ban la 482913", "482913 de xac nhan", "Ma\u0303 482913", "4829\nis your code",
        "code 123456789"
    )

    @Test
    fun `the word may touch the digits and may be written with a space, a dash or neither`() = assertFound(
        "OTP123456", "code123456", "123456code", "Use 123456 to sign in", "Sign-in: 123456", "123456 for your signin", "sign  in 123456",
        "\u0110\u0103ng nh\u1EADp: 482913", "482913 de dang nhap", "DANG NHAP 482913", "M\u00C3482913"
    )

    @Test
    fun `digits are found in any writing and with separators between them`() = assertFound(
        "Your code is 12-34-56", "Code: 1 2 3 4 5 6", "Your code is 123\u2013456", "Your code is 123\u00A0456", "Your code is 1 - 2 - 3 - 4",
        "Your code is \uFF11\uFF12\uFF13\uFF14\uFF15\uFF16", "Your code is 123\u200B456", "Your c\u200Bode is 1\u20602\u20603\u20604",
        "Your \uFF43\uFF4F\uFF44\uFF45 is 1234", "Your code is \u0661\u0662\u0663\u0664", "Your code is 1\uFE0F\u20E32\uFE0F\u20E33\uFE0F\u20E34\uFE0F\u20E3",
        "Your code is 12.34.56"
    )

    @Test
    fun `small letters mixed with digits are found`() =
        assertFound("Your code is ab12cd", "Your code is abcde7", "Your code is x7k-9qf", "Your code is 7-a-b-c")

    @Test
    fun `a number alone, a word alone and shorter ones are not codes`() {
        listOf(
            "Meet at 1400", "What is the code?", "code 123", "barcode 123456", "Your code is ABCDEF", "m\u00E0 2026", "codeine 1234", ""
        ).forEach { assertFalse(finder.hasCode(it), it) }
        assertFalse(CodeFinder(emptyList()).hasCode("code 123456"))
    }

    @Test
    fun `a very long text is searched without a failure`() {
        assertFalse(finder.hasCode("a-".repeat(200_000) + "code"))
        assertFalse(finder.hasCode("1:".repeat(200_000) + "code"))
        assertTrue(finder.hasCode("1".repeat(200_000) + " code"))
    }
}
