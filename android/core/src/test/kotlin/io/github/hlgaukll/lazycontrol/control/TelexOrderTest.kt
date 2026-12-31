package io.github.hlgaukll.lazycontrol.control

import java.text.Normalizer
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class TelexOrderTest {
    private class Part(val base: Char, val mark: Char?)

    @Test
    fun `words come out right in four orders of keys`() = assertEquals(emptyList<String>(), wrong(words.split(' ', '\n').filter { it.isNotBlank() }))

    @Test
    fun `every rhyme comes out right with every tone`() {
        val written = rhymes.split(' ', '\n').flatMap { rhyme ->
            val vowels = rhyme.takeWhile { it in VOWELS }
            val last = rhyme.drop(vowels.length)
            val marked = vowels.indexOfLast { it in MARKED_VOWELS }
            val place = when {
                marked >= 0 -> marked
                vowels.length == 1 || vowels.length == 2 && last.isEmpty() -> 0
                else -> 1
            }
            val tones = if (last in listOf("c", "ch", "p", "t")) "\u0301\u0323" else "\u0301\u0300\u0309\u0303\u0323"
            tones.map { Normalizer.normalize(rhyme.take(place + 1) + it + rhyme.drop(place + 1), Normalizer.Form.NFC) }
        }
        assertEquals(emptyList<String>(), listOf("", "h", "th", "đ").flatMap { first -> wrong(written.map { first + it }) })
    }

    private fun wrong(words: List<String>) = words.flatMap { word ->
        orders(word).flatMap { listOf(it to word, it.uppercase() to word.uppercase()) }.filter { (keys, result) -> typed(keys) != result }.map { "$it ${typed(it.first)}" }
    }

    private fun orders(word: String): List<String> {
        val (parts, tone) = read(word)
        val base = parts.map { it.base }.joinToString("")
        val marks = parts.mapNotNull { it.mark }.filterIndexed { index, mark -> mark != 'w' || parts.mapNotNull { it.mark }.indexOf('w') == index }.joinToString("")
        val vowel = parts.indexOfLast { it.mark != null && it.base != 'd' }.takeIf { it >= 0 } ?: parts.indexOfLast { it.base in "aeiouy" }
        val afterVowel = parts.withIndex().joinToString("") { (index, part) -> keysOf(part) + if (index == vowel) tone else "" }
        return listOf(parts.joinToString("", transform = ::keysOf) + tone, base + marks + tone, afterVowel, base + tone + marks)
    }

    private fun keysOf(part: Part) = "${part.base}${part.mark ?: ""}"

    private fun read(word: String): Pair<List<Part>, String> {
        val parts = mutableListOf<Part>()
        var tone = ""
        Normalizer.normalize(word, Normalizer.Form.NFD).forEach { char ->
            when (char) {
                '\u0302' -> parts += parts.removeAt(parts.lastIndex).let { Part(it.base, it.base) }
                '\u0306', '\u031B' -> parts += parts.removeAt(parts.lastIndex).let { Part(it.base, 'w') }
                '\u0301' -> tone = "s"
                '\u0300' -> tone = "f"
                '\u0309' -> tone = "r"
                '\u0303' -> tone = "x"
                '\u0323' -> tone = "j"
                'đ' -> parts += Part('d', 'd')
                else -> parts += Part(char, null)
            }
        }
        return parts to tone
    }

    private fun typed(keys: String): String {
        val word = TelexWord()
        return keys.fold("") { text, key -> word.type(key).let { text.dropLast(it.removed) + it.text } }
    }

    private companion object {
        const val VOWELS = "aăâeêioôơuưy"
        const val MARKED_VOWELS = "ăâêôơư"
        val rhymes = """
            a ac ach ai am an ang anh ao ap at au ay ăc ăm ăn ăng ăp ăt âc âm ân âng âp ât âu ây e ec em en eng eo ep et ê êch êm ên ênh êp êt êu
            i ia ich im in inh ip it iu iêc iêm iên iêng iêp iêt iêu o oa oac oach oai oam oan oang oanh oao oap oat oay oăc oăm oăn oăng oăt oc oe oem oen oeo oet
            oi om on ong op ot ô ôc ôi ôm ôn ông ôp ôt ơ ơi ơm ơn ơp ơt u ua uân uâng uât uây uc uê uêch uênh ui um un ung uơ uôc uôi uôm uôn uông uôt up ut
            uy uya uych uyên uyêt uynh uyp uyt uyu ư ưa ưc ưi ưm ưn ưng ươc ươi ươm ươn ương ươp ươt ươu ưt ưu y yêm yên yêng yêt yêu
        """.trimIndent()
        val words = """
            ba bà bá bả bã bạ ma mà má mả mã mạ
            toàn toán tỏa tọa hòa hóa hỏa họa hõa lòe lóe khỏe thủy thúy thủy tùy tụy hủy lũy
            nghiêng nghiễm nghiện nghĩa nghỉ nghĩ nghệ nghề nghé ngã ngả ngạ ngoại ngoái ngoải ngoài ngoãi ngoáy ngoảy
            yêu yếu yểu yên yến yết yếm yểng kiều kiểu kiệu kiếu tiêu tiếu liễu nhiễu nhiều diệu diều
            oai oải oái oại khoai khoái khoải xoài xoãi loại hoài hoại thoải thoái thoại
            oay xoay xoáy xoảy loay hoáy ngoáy khoáy
            khoeo ngoéo ngoẹo ngoằn ngoèo loẹt xoẹt toét choèn hoen hoẻn
            khuấy quây quấy quẩy khuây nguây nguẩy ngoay ngoảy
            tuổi cuối cuội suối chuối đuổi đuối nuôi nguôi nguội muối muỗi muộn buổi buồi ruồi ruỗi
            khuya khuỷu khuỵu khúc tuya
            chuyên chuyện chuyến chuyển truyền truyện thuyền tuyến tuyển tuyên quyền quyển quyến nguyễn nguyên nguyện huyền huyện huyết khuyết khuyên khuyến tuyết
            ngoắt ngoặc hoặc hoắc loắt choắt thoắt xoắn xoăn hoẵng loằng ngoằng quắp quặp quắc quăng quẳng quẵng quặng
            khuỳnh huỳnh huỵch uỵch quỳnh quýnh quỵt quýt huýt suýt tuýp xuýt
            mười mươi tươi tưới tưởi người ngửi ngươi rưỡi rượi cười cưới cưỡi lưỡi lưới đười ươi
            rượu rươu hươu khướu bướu bươu
            ương ướng ưởng ưỡn ướt ượt ước ược lược được đường đương đứng đựng nước nược người trường trưởng trượng thương thưởng thượng hướng hưởng
            mưa mửa mữa mựa cửa của chùa chúa chữa chứa thừa thửa sữa sửa lửa lựa ngựa ngứa
            mùa múa mũa lụa lúa rùa rủa vua đùa đũa
            thuở huơ quơ quớ quờ quở
            gì giờ già giá giả giã giạ gia giữa giữ giứ giường giếng giết giặt gìn giêng gió giò giỏ giỗ giơ giới giỡn giũ giục giùm giun giuộc gioăng
            quê quế quệ quốc quyển quyền quý quỷ quỹ quỵ quả quạ quà quần quận quân quẩn quét quen quẹt quẹo quại quái quai quàng quãng quảng quặt quắt quất quật
            đắng đẳng đặng đẵng đất đật đấu đẩu đậu đầu đâu đây đấy đẩy đậy đầy
            ấm ẩm ậm ẫm ớt ợ ở ỡ ổi ối ội ôi ủng ũng ứng ựa ứa ửng ỷ ỹ ỵ
            bằng bẳng bẵng bặng bắc bặc cắp cặp cắt cặt ăn ẵm
            kẻng xẻng leng xà beng kém kẽm kệnh kênh kếch xù chênh vênh bệnh mệnh lệnh
            tiếng việt được gõ đúng phở bún chả giò nem rán bánh chưng cà phê sữa đá trà chanh
            huân huấn khuân khuẩn luân luận luật xuất thuật nhuận nhuần tuần tuấn xuân quầng khuâng
            uể oải uẩn uất ủy ùn ụt
        """.trimIndent()
    }
}
