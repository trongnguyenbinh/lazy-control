package io.github.hlgaukll.lazycontrol.touchtest

import java.io.PipedInputStream
import java.io.PipedOutputStream
import kotlin.concurrent.thread
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(20)
class TouchAnswersTest {
    @Test
    fun `a byte of the program comes back and each touch is one byte`() {
        val answers = TouchAnswers()
        answers.tell(TouchSignal.DOWN)
        val questions = PipedOutputStream()
        val input = PipedInputStream(questions)
        val back = PipedInputStream()
        val output = PipedOutputStream(back)
        val serving = thread { answers.serve(input, output) }
        questions.write(200)
        questions.flush()
        assertEquals(200, back.read())
        TouchSignal.entries.forEach(answers::tell)
        assertEquals(listOf(1, 2, 3, 4), List(4) { back.read() })
        questions.close()
        serving.join()
        answers.tell(TouchSignal.DOWN)
        assertEquals(0, back.available())
    }
}
