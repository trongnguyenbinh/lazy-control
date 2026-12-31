package io.github.hlgaukll.lazycontrol.touchtest

import android.app.Activity
import android.os.Bundle
import android.view.Gravity
import android.view.MotionEvent
import android.view.WindowManager
import android.widget.TextView
import io.github.hlgaukll.lazycontrol.R

class TouchTestActivity : Activity() {
    private val answers = TouchAnswers()
    private val socket = TouchTestSocket(answers)

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        setContentView(TextView(this).apply {
            setText(R.string.touch_test_hint)
            gravity = Gravity.CENTER
        })
    }

    override fun onStart() {
        super.onStart()
        socket.open()
    }

    override fun onStop() {
        socket.close()
        super.onStop()
    }

    override fun dispatchTouchEvent(event: MotionEvent): Boolean {
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                window.decorView.requestUnbufferedDispatch(event)
                answers.tell(TouchSignal.DOWN)
            }
            MotionEvent.ACTION_MOVE -> answers.tell(TouchSignal.MOVE)
            MotionEvent.ACTION_UP -> answers.tell(TouchSignal.UP)
            MotionEvent.ACTION_CANCEL -> answers.tell(TouchSignal.CANCEL)
        }
        return super.dispatchTouchEvent(event)
    }
}
