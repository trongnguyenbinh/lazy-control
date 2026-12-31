package io.github.hlgaukll.lazycontrol.control

data class Screen(val width: Int, val height: Int, val density: Double, val longPressTime: Long) {
    init {
        require(width > 1 && height > 1 && density > 0 && longPressTime > 0) { "The screen has no size." }
    }

    val right: Double get() = (width - 1).toDouble()
    val bottom: Double get() = (height - 1).toDouble()
    val center: Point get() = Point(right / 2, bottom / 2)

    fun clamp(point: Point) = Point(point.x.coerceIn(0.0, right), point.y.coerceIn(0.0, bottom))
}
