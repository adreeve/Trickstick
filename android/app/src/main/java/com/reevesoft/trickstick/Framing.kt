package com.reevesoft.trickstick

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.RectF
import androidx.core.graphics.createBitmap
import androidx.core.graphics.scale

/** A picture and how it is placed in the wand's 160 x 128 frame. Immutable, so the screen redraws on each change. */
class Framing private constructor(
    /** The picture at full size, then half size, quarter size and so on, for smooth shrinking. */
    private val levels: List<Bitmap>,
    private val scale: Float, private val left: Float, private val top: Float
) {
    private val image get() = levels[0]
    private val fitScale get() = minOf(W / image.width, H / image.height)
    private val fillScale get() = maxOf(W / image.width, H / image.height)

    fun fit() = centered(fitScale)
    fun fill() = centered(fillScale)
    private fun centered(s: Float) = Framing(levels, s, (W - image.width * s) / 2, (H - image.height * s) / 2)

    fun rotate() = transformed(Matrix().apply { postRotate(90f) })
    fun mirror() = transformed(Matrix().apply { postScale(-1f, 1f) })
    private fun transformed(m: Matrix): Framing {
        val whole = scale < fillScale * 0.999f
        val turned = of(Bitmap.createBitmap(image, 0, 0, image.width, image.height, m, true))
        return if (whole) turned.fit() else turned
    }

    /** Moves by (dx, dy) and zooms around (x, y), all in wand pixels. */
    fun moved(x: Float, y: Float, dx: Float, dy: Float, zoom: Float): Framing {
        val s = (scale * zoom).coerceIn(fitScale, maxOf(fillScale * 8, 1f))
        return Framing(levels, s,
            limit(x + dx - (x - left) * s / scale, image.width * s, W),
            limit(y + dy - (y - top) * s / scale, image.height * s, H))
    }

    private fun limit(pos: Float, size: Float, frame: Float) =
        if (size <= frame) (frame - size) / 2 else pos.coerceIn(frame - size, 0f)

    /** The framed picture. Zoom 1 gives exactly what is sent to the wand. */
    fun render(zoom: Int = 1): Bitmap {
        val result = createBitmap(StickImage.WIDTH * zoom, StickImage.HEIGHT * zoom)
        val canvas = Canvas(result)
        canvas.drawColor(Color.BLACK)
        val width = image.width * scale * zoom
        // The smallest version that is still at least as large as needed.
        val source = levels.last { it === image || it.width >= width }
        canvas.drawBitmap(source, null,
            RectF(left * zoom, top * zoom, left * zoom + width, top * zoom + image.height * scale * zoom),
            Paint(Paint.FILTER_BITMAP_FLAG))
        return result
    }

    companion object {
        private const val W = StickImage.WIDTH.toFloat()
        private const val H = StickImage.HEIGHT.toFloat()

        fun of(image: Bitmap): Framing {
            val levels = mutableListOf(image)
            while (levels.last().width >= 2 && levels.last().height >= 2)
                levels += levels.last().let { it.scale(it.width / 2, it.height / 2) }
            return Framing(levels, 1f, 0f, 0f).fill()
        }
    }
}
