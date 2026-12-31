package io.github.hlgaukll.lazycontrol.control

import java.text.Normalizer
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory

class TelexWordTest {
    @TestFactory
    fun `the rows of the table of keys`() = tests(
        "aa" to "â", "ee" to "ê", "oo" to "ô", "aw" to "ă", "ow" to "ơ", "uw" to "ư", "uow" to "uơ", "duongw" to "dương", "dd" to "đ",
        "as" to "á", "af" to "à", "ar" to "ả", "ax" to "ã", "aj" to "ạ", "asz" to "a", "vietej" to "việt", "dod" to "đo", "asf" to "à",
        "aaa" to "aa", "ass" to "as", "ddd" to "dd", "aww" to "aw", "DD" to "Đ", "Dd" to "Đ", "AS" to "Á", "As" to "Á",
        "s" to "s", "w" to "w", "file" to "file", "expect" to "expect", "test" to "tét", "tesst" to "test"
    )

    @TestFactory
    fun `the rows of the table of places`() = tests(
        "tieengs" to "tiếng", "dduowngf" to "đường", "gif" to "gì", "toans" to "toán", "hoaf" to "hòa", "thuyr" to "thủy", "mias" to "mía",
        "ngoaif" to "ngoài", "quys" to "quý", "giaf" to "già"
    )

    @TestFactory
    fun `the tone moves when the word grows`() = tests(
        "hof" to "hò", "hofa" to "hòa", "hofan" to "hoàn", "tieng" to "tieng", "tiengs" to "tiéng", "tiengse" to "tiếng", "khuyru" to "khuỷu",
        "gifa" to "già", "qusy" to "quý", "muaf" to "mùa", "muafw" to "mừa", "nguowfi" to "người", "ngoeof" to "ngoèo", "huyfnh" to "huỳnh"
    )

    @TestFactory
    fun `uo with w has one horn until more follows`() = tests(
        "thuow" to "thuơ", "thuowr" to "thuở", "thuorw" to "thuở", "huow" to "huơ", "quow" to "quơ", "uwow" to "uơ", "thuown" to "thươn", "thuowng" to "thương",
        "thuowrng" to "thưởng", "muowi" to "mươi", "muowif" to "mười", "muowfi" to "mười", "ruowu" to "rươu", "ruowuj" to "rượu", "ruowju" to "rượu",
        "thuow<n" to "thun", "thuowr<n" to "thun", "THUOW<N" to "THUN", "thuowng<<<n" to "thưn", "thuow<w" to "thư", "thuow<nk" to "thunk", "thuow<ow" to "thuơ",
        "duongw" to "dương", "THUOWR" to "THUỞ", "thuowng<<" to "thươ", "thuowng<<r" to "thuở", "thuoww" to "thuow"
    )

    @TestFactory
    fun `a syllable with a stop at its end takes two tones`() = tests(
        "tets" to "tét", "tetj" to "tẹt", "tetx" to "tetx", "tetf" to "tetf", "tetr" to "tetr", "tex" to "tẽ", "text" to "text", "tefxt" to "tefxt",
        "tefst" to "tét", "tesxt" to "tesxt", "tetsf" to "tetsf", "tatfs" to "tatfs", "vietef" to "vietef", "caps" to "cáp", "capf" to "capf", "cacs" to "các", "cacsr" to "cacsr",
        "sachs" to "sách", "sachf" to "sachf", "safch" to "safch", "tesz" to "te", "tetsz" to "tet", "tanhf" to "tành", "tefn" to "tèn"
    )

    @TestFactory
    fun `names of places have kr and a final k after a with a breve`() = tests(
        "Kroong" to "Krông", "DDawks" to "Đắk", "ddawsk" to "đắk", "Lawks" to "Lắk", "lawk" to "lăk", "lawkf" to "lawkf", "lawfk" to "lawfk", "daks" to "daks", "book" to "book", "laak" to "laak"
    )

    @TestFactory
    fun `an undone key ends the marks of the word`() = tests(
        "eee" to "ee", "ooo" to "oo", "oww" to "ow", "uww" to "uw", "uoww" to "uow", "aaas" to "aas", "asss" to "ass", "aff" to "af",
        "ajjj" to "ajj", "DDD" to "DD", "xooong" to "xoong", "dddd" to "ddd", "vieetss" to "viêts", "awww" to "aww"
    )

    @TestFactory
    fun `upper case follows the letter that is changed`() = tests(
        "dD" to "đ", "aA" to "â", "Aa" to "Â", "VIEETJ" to "VIỆT", "Vieetj" to "Việt", "UOW" to "UƠ", "Uow" to "Uơ", "UOWNG" to "ƯƠNG", "aS" to "á", "EXPECT" to "EXPECT"
    )

    @TestFactory
    fun `a mark replaces another one`() = tests("aaw" to "ă", "awa" to "â", "oow" to "ơ", "owo" to "ô", "uoow" to "uơ", "dduwowngf" to "đường", "az" to "az")

    @TestFactory
    fun `ordinary English words that are no syllable stay`() = (
        "file window trains gains mask task ask expect text next left soft gift lift with hello the and android google email screen phone change button search world code happy banana keyboard " +
            "you your please thanks work week follow school street question quick jump brown fox lazy dog over zebra zoo project " +
            "windows control delete print no when what which while where wow www https system server class public private static " +
            "return switch string Friday Wednesday"
        ).split(' ').map { word -> dynamicTest(word) { assertEquals(word, typed(word)) } }

    @TestFactory
    fun `English words that look like a syllable are changed`() = tests("is" to "í", "of" to "ò", "has" to "há", "car" to "cả", "data" to "dât", "message" to "mesage", "yes" to "ýe", "queue" to "quêu")

    @TestFactory
    fun `ordinary Vietnamese words, marks at once and at the end`() = words.split(' ', '\n').filter { it.isNotBlank() }.map { word ->
        dynamicTest(word) {
            assertEquals(word, typed(keysOf(word, isAtOnce = true)))
            assertEquals(word, typed(keysOf(word, isAtOnce = false)))
            assertEquals(word.uppercase(), typed(keysOf(word, isAtOnce = true).uppercase()))
        }
    }

    @Test
    fun `only the changed end is replaced`() {
        val word = TelexWord()
        val changes = "vieetj".map { word.type(it).let { change -> change.removed to change.text } }
        assertEquals(listOf(0 to "v", 0 to "i", 0 to "e", 1 to "ê", 0 to "t", 2 to "ệt"), changes)
        val other = TelexWord()
        assertEquals(listOf(0 to "h", 0 to "o", 1 to "ò", 0 to "a", 2 to "oàn"), "hofan".map { other.type(it).let { change -> change.removed to change.text } })
    }

    @Test
    fun `backspace takes the last letter with its keys`() {
        assertEquals("tiến", typed("tieengs<"))
        assertEquals("tiếng", typed("tieengs<g"))
        assertEquals("toán", typed("toans<n"))
        assertEquals("tói", typed("toans<<is"))
        assertEquals("toi", typed("toans<<i"))
        assertEquals("hò", typed("hoaf<"))
        assertEquals("expek", typed("expect<<k"))
    }

    @Test
    fun `an emptied word starts anew`() {
        val word = TelexWord()
        "expect".forEach { word.type(it) }
        assertFalse(word.isEmpty)
        repeat(6) { word.removeLast() }
        assertTrue(word.isEmpty)
        word.type('a')
        assertEquals("á", word.type('s').text)
        word.removeLast()
        assertTrue(word.isEmpty)
        word.removeLast()
        assertEquals("s", word.type('s').text)
    }

    @Test
    fun `a word of endless keys ends its marks`() {
        val typed = typed("a" + "sf".repeat(200))
        assertTrue(typed.endsWith("sfsf"))
        assertEquals(401, typed.length)
    }

    private fun tests(vararg rows: Pair<String, String>) = rows.map { (keys, result) -> dynamicTest("$keys gives $result") { assertEquals(result, typed(keys)) } }

    private fun typed(keys: String): String {
        val word = TelexWord()
        return keys.fold("") { text, key ->
            if (key == '<') {
                word.removeLast()
                text.dropLast(1)
            } else {
                val change = word.type(key)
                text.dropLast(change.removed) + change.text
            }
        }
    }

    private fun keysOf(word: String, isAtOnce: Boolean): String {
        var keys = ""
        var marks = ""
        var tone = ""
        for (char in Normalizer.normalize(word, Normalizer.Form.NFD)) {
            when (char) {
                '\u0302' -> if (isAtOnce) keys += keys.last() else marks += keys.last()
                '\u0306', '\u031B' -> if (isAtOnce) keys += 'w' else if ('w' !in marks) marks += 'w'
                '\u0301' -> tone = "s"
                '\u0300' -> tone = "f"
                '\u0309' -> tone = "r"
                '\u0303' -> tone = "x"
                '\u0323' -> tone = "j"
                'đ' -> if (isAtOnce) keys += "dd" else { keys += "d"; marks += "d" }
                else -> keys += char
            }
        }
        return keys + marks + tone
    }

    private companion object {
        val words = """
            tiếng việt được gõ đúng xin chào các bạn hôm nay trời đẹp quá chúng ta đi ăn phở ở đường lê lợi không biết người nào giỏi hơn
            một hai ba bốn năm sáu bảy tám chín mười trăm nghìn triệu tỷ nhà cửa bàn ghế giường tủ sách vở bút thước giấy điện thoại máy tính
            chuột bàn phím màn hình cửa sổ thư mục tệp ảnh nhạc phim yêu yếu yên uống ướt oanh oải ưa ấm áo ếch ổi ủng ôm ứng ít im in
            gì giờ già giá giữa giữ giếng giết giặt gìn giêng gió quê quốc quyển quyền quý quà quần quăng quở quét quen khuya khuỷu ngoằn ngoèo
            ngoéo xoắn xoăn hoa hòa hóa thủy thúy tùy hủy huỳnh khoẻ khoảng khoác loài loại ngoài xoài xoáy thoát hoạt hoàn toán tuần xuân luật
            thuế thuê huệ tuệ khuyên tuyết chuyện nguyễn nguyệt truyền rượu bướu hươu lưu cứu mưu hưu nghỉ nguều khuều ngoau ngoáu nghiêng nghề ngủ nghe ngành nhanh
            phương hướng trường học sinh viên giáo thầy cô mẹ bố ông bà anh chị em con cháu chó mèo gà vịt lợn trâu bò ngựa kẻo kéo keo
            thích ghét buồn vui khóc cười nói nghĩ hiểu hỏi trả lời đầu tóc mắt mũi miệng tay chân bụng lưng đau khỏi bệnh thuốc
            muối mía múa mùa mưa cua của chùa vừa thứ hai tuổi cuối suối nuôi buổi ngày tháng cũng những với và là thì mà rồi sẽ đã đang
            về đến từ trong trên dưới trước sau bên cạnh giữa xa gần rất lắm nhiều ít kiểu kêu nếu đều trêu lều diều chiều sớm
            thuở huơ quơ quờ thương mười mươi rượu tươi cướp mượt nước đẹp tập lạc sạch tiếp tuyệt
            khuếch huých huỵch đoạn ngoan loạn xoong boong quẹo quỳnh quậy quay quyết bất khuất
        """.trimIndent().replace("khoẻ", "khỏe").replace("xoong", "").replace("boong", "")
    }
}
