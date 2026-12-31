package io.github.hlgaukll.lazycontrol.control

internal class Key private constructor(val code: Int, val plain: Char? = null, val shifted: Char? = plain) {
    val isLetter: Boolean get() = plain in 'a'..'z'

    companion object {
        const val ENTER = 66
        const val BACKSPACE = 67
        const val KEYPAD_ENTER = 160

        private const val FIRST_LETTER_USAGE = 0x04
        private const val FIRST_LETTER_CODE = 29
        private const val FIRST_FUNCTION_USAGE = 0x3A
        private const val FIRST_FUNCTION_CODE = 131
        private const val FUNCTION_KEYS = 12
        private const val FIRST_DIGIT_USAGE = 0x1E
        private const val FIRST_KEYPAD_DIGIT_USAGE = 0x59
        private const val DIGIT_ZERO_CODE = 7
        private const val KEYPAD_ZERO_CODE = 144
        private const val DIGITS = "1234567890"
        private const val SHIFTED_DIGITS = "!@#$%^&*()"

        private val letters = ('a'..'z').withIndex().associate { (index, letter) ->
            FIRST_LETTER_USAGE + index to Key(FIRST_LETTER_CODE + index, letter, letter.uppercaseChar())
        }
        private val digits = DIGITS.withIndex().associate { (index, digit) ->
            FIRST_DIGIT_USAGE + index to Key(DIGIT_ZERO_CODE + digit.digitToInt(), digit, SHIFTED_DIGITS[index])
        }
        private val keypadDigits = DIGITS.withIndex().associate { (index, digit) ->
            FIRST_KEYPAD_DIGIT_USAGE + index to Key(KEYPAD_ZERO_CODE + digit.digitToInt(), digit)
        }
        private val functions = (0 until FUNCTION_KEYS).associate { FIRST_FUNCTION_USAGE + it to Key(FIRST_FUNCTION_CODE + it) }
        private val signs = mapOf(
            0x2C to Key(62, ' '), 0x2D to Key(69, '-', '_'), 0x2E to Key(70, '=', '+'), 0x2F to Key(71, '[', '{'), 0x30 to Key(72, ']', '}'),
            0x31 to Key(73, '\\', '|'), 0x32 to Key(73, '\\', '|'), 0x33 to Key(74, ';', ':'), 0x34 to Key(75, '\'', '"'), 0x35 to Key(68, '`', '~'),
            0x36 to Key(55, ',', '<'), 0x37 to Key(56, '.', '>'), 0x38 to Key(76, '/', '?'), 0x64 to Key(73, '\\', '|'),
            0x54 to Key(154, '/'), 0x55 to Key(155, '*'), 0x56 to Key(156, '-'), 0x57 to Key(157, '+'), 0x63 to Key(158, '.')
        )
        private val others = mapOf(
            0x28 to Key(ENTER), 0x2A to Key(BACKSPACE), 0x2B to Key(61), 0x49 to Key(124), 0x4A to Key(122), 0x4B to Key(92),
            0x4C to Key(112), 0x4D to Key(123), 0x4E to Key(93), 0x4F to Key(22), 0x50 to Key(21), 0x51 to Key(20), 0x52 to Key(19),
            0x58 to Key(KEYPAD_ENTER)
        )
        private val all = letters + digits + keypadDigits + functions + signs + others

        fun of(usage: Int): Key? = all[usage]
    }
}
