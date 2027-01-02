package com.reevesoft.trickstick

/** Picture format and slot rules. See PROTOCOL.md. */
object StickImage {
    const val WIDTH = 160
    const val HEIGHT = 128
    const val BYTE_COUNT = WIDTH * HEIGHT * 3
    const val PICTURE_COUNT = 50

    /** Pictures 1-50 use the even slots 0-98. Higher slots wrap or can't be reached. */
    fun slotFor(picture: Int): Int {
        require(picture in 1..PICTURE_COUNT)
        return (picture - 1) * 2
    }

    /** Takes ARGB pixels row by row. Gives columns right to left, each top to bottom, as blue, green, red. */
    fun encode(pixels: IntArray): ByteArray {
        require(pixels.size == WIDTH * HEIGHT)
        val data = ByteArray(BYTE_COUNT)
        var i = 0
        for (x in WIDTH - 1 downTo 0)
            for (y in 0 until HEIGHT) {
                val c = pixels[y * WIDTH + x]
                data[i++] = c.toByte()
                data[i++] = (c shr 8).toByte()
                data[i++] = (c shr 16).toByte()
            }
        return data
    }
}
