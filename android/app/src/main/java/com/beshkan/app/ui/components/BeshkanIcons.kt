package com.beshkan.app.ui.components

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

@Composable
fun BoltIcon(color: Color, size: Dp = 20.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val w = this.size.width
        val h = this.size.height
        val path = Path().apply {
            moveTo(w * 0.56f, h * 0.08f)
            lineTo(w * 0.18f, h * 0.56f)
            lineTo(w * 0.48f, h * 0.56f)
            lineTo(w * 0.42f, h * 0.92f)
            lineTo(w * 0.82f, h * 0.44f)
            lineTo(w * 0.52f, h * 0.44f)
            close()
        }
        drawPath(path, color = color)
    }
}

@Composable
fun SearchIcon(color: Color, size: Dp = 20.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val stroke = Stroke(width = this.size.minDimension * 0.11f, cap = StrokeCap.Round)
        val r = this.size.minDimension * 0.28f
        val c = Offset(this.size.width * 0.44f, this.size.height * 0.44f)
        drawCircle(color = color, radius = r, center = c, style = stroke)
        drawLine(
            color = color,
            start = Offset(c.x + r * 0.72f, c.y + r * 0.72f),
            end = Offset(this.size.width * 0.86f, this.size.height * 0.86f),
            strokeWidth = stroke.width,
            cap = StrokeCap.Round
        )
    }
}

@Composable
fun GlobeIcon(color: Color, size: Dp = 20.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val sw = this.size.minDimension * 0.09f
        val r = this.size.minDimension * 0.39f
        val c = Offset(this.size.width / 2f, this.size.height / 2f)
        drawCircle(color = color, radius = r, center = c, style = Stroke(sw))
        drawOval(
            color = color,
            topLeft = Offset(c.x - r * 0.48f, c.y - r),
            size = Size(r * 0.96f, r * 2f),
            style = Stroke(sw * 0.9f)
        )
        drawLine(color, Offset(c.x - r, c.y), Offset(c.x + r, c.y), strokeWidth = sw * 0.85f)
        drawLine(color, Offset(c.x - r * 0.84f, c.y - r * 0.46f), Offset(c.x + r * 0.84f, c.y - r * 0.46f), strokeWidth = sw * 0.75f)
        drawLine(color, Offset(c.x - r * 0.84f, c.y + r * 0.46f), Offset(c.x + r * 0.84f, c.y + r * 0.46f), strokeWidth = sw * 0.75f)
    }
}

@Composable
fun SettingsIcon(color: Color, size: Dp = 20.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val w = this.size.width
        val h = this.size.height
        val c = Offset(w / 2f, h / 2f)
        val rOuter = w * 0.40f
        val rInner = w * 0.28f
        val sw = w * 0.12f
        for (i in 0 until 8) {
            val angle = i * Math.PI / 4.0
            val sx = c.x + (rInner * kotlin.math.cos(angle)).toFloat()
            val sy = c.y + (rInner * kotlin.math.sin(angle)).toFloat()
            val ex = c.x + (rOuter * kotlin.math.cos(angle)).toFloat()
            val ey = c.y + (rOuter * kotlin.math.sin(angle)).toFloat()
            drawLine(color, Offset(sx, sy), Offset(ex, ey), strokeWidth = sw, cap = StrokeCap.Round)
        }
        drawCircle(color = color, radius = rInner * 0.92f, center = c, style = Stroke(w * 0.10f))
    }
}

@Composable
fun GamepadIcon(color: Color, size: Dp = 20.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val w = this.size.width
        val h = this.size.height
        drawRoundRect(
            color = color,
            topLeft = Offset(w * 0.10f, h * 0.28f),
            size = Size(w * 0.80f, h * 0.46f),
            cornerRadius = CornerRadius(w * 0.22f, w * 0.22f)
        )
        drawLine(Color.White, Offset(w * 0.27f, h * 0.51f), Offset(w * 0.43f, h * 0.51f), strokeWidth = w * 0.08f, cap = StrokeCap.Round)
        drawLine(Color.White, Offset(w * 0.35f, h * 0.43f), Offset(w * 0.35f, h * 0.59f), strokeWidth = w * 0.08f, cap = StrokeCap.Round)
        drawCircle(Color.White, radius = w * 0.05f, center = Offset(w * 0.64f, h * 0.46f))
        drawCircle(Color.White, radius = w * 0.05f, center = Offset(w * 0.74f, h * 0.56f))
    }
}

@Composable
fun DiscordIcon(color: Color = Color(0xFF5865F2), size: Dp = 22.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val w = this.size.width
        val h = this.size.height
        val path = Path().apply {
            moveTo(w * 0.20f, h * 0.26f)
            quadraticTo(w * 0.50f, h * 0.16f, w * 0.80f, h * 0.26f)
            quadraticTo(w * 0.92f, h * 0.52f, w * 0.84f, h * 0.76f)
            quadraticTo(w * 0.68f, h * 0.84f, w * 0.60f, h * 0.76f)
            lineTo(w * 0.56f, h * 0.68f)
            lineTo(w * 0.44f, h * 0.68f)
            lineTo(w * 0.40f, h * 0.76f)
            quadraticTo(w * 0.32f, h * 0.84f, w * 0.16f, h * 0.76f)
            quadraticTo(w * 0.08f, h * 0.52f, w * 0.20f, h * 0.26f)
            close()
        }
        drawPath(path, color = color)
        drawCircle(Color.White, radius = w * 0.08f, center = Offset(w * 0.36f, h * 0.50f))
        drawCircle(Color.White, radius = w * 0.08f, center = Offset(w * 0.64f, h * 0.50f))
    }
}

@Composable
fun MoreDotsIcon(color: Color, size: Dp = 22.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val cx = this.size.width / 2f
        val r = this.size.minDimension * 0.09f
        drawCircle(color, r, Offset(cx, this.size.height * 0.24f))
        drawCircle(color, r, Offset(cx, this.size.height * 0.50f))
        drawCircle(color, r, Offset(cx, this.size.height * 0.76f))
    }
}

@Composable
fun ChevronDownIcon(color: Color, size: Dp = 18.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val w = this.size.width
        val h = this.size.height
        val path = Path().apply {
            moveTo(w * 0.22f, h * 0.38f)
            lineTo(w * 0.50f, h * 0.66f)
            lineTo(w * 0.78f, h * 0.38f)
        }
        drawPath(path, color = color, style = Stroke(width = w * 0.11f, cap = StrokeCap.Round, join = StrokeJoin.Round))
    }
}

@Composable
fun CheckmarkIcon(color: Color, size: Dp = 14.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val w = this.size.width
        val h = this.size.height
        val path = Path().apply {
            moveTo(w * 0.16f, h * 0.52f)
            lineTo(w * 0.42f, h * 0.78f)
            lineTo(w * 0.86f, h * 0.24f)
        }
        drawPath(path, color = color, style = Stroke(width = w * 0.16f, cap = StrokeCap.Round, join = StrokeJoin.Round))
    }
}

@Composable
fun ConfigIcon(color: Color, size: Dp = 20.dp) {
    Canvas(modifier = Modifier.size(size)) {
        val w = this.size.width
        val h = this.size.height
        val sw = w * 0.10f
        drawRoundRect(
            color = color,
            topLeft = Offset(w * 0.14f, h * 0.14f),
            size = Size(w * 0.72f, h * 0.30f),
            cornerRadius = CornerRadius(w * 0.08f, w * 0.08f),
            style = Stroke(sw)
        )
        drawRoundRect(
            color = color,
            topLeft = Offset(w * 0.14f, h * 0.56f),
            size = Size(w * 0.72f, h * 0.30f),
            cornerRadius = CornerRadius(w * 0.08f, w * 0.08f),
            style = Stroke(sw)
        )
        drawCircle(color = color, radius = w * 0.06f, center = Offset(w * 0.30f, h * 0.29f))
        drawCircle(color = color, radius = w * 0.06f, center = Offset(w * 0.30f, h * 0.71f))
    }
}
