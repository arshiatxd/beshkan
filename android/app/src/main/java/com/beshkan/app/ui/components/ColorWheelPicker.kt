package com.beshkan.app.ui.components

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.beshkan.app.model.ThemePalette
import com.beshkan.app.ui.theme.LocalBeshkanColors
import kotlin.math.PI
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.hypot
import kotlin.math.sin

@Composable
fun ColorWheelPicker(
    selectedColor: Color,
    onColorChanged: (Color) -> Unit,
    modifier: Modifier = Modifier
) {
    val colors = LocalBeshkanColors.current
    val initialHsv = remember(selectedColor) {
        val arr = FloatArray(3)
        android.graphics.Color.RGBToHSV(
            (selectedColor.red * 255).toInt(),
            (selectedColor.green * 255).toInt(),
            (selectedColor.blue * 255).toInt(),
            arr
        )
        arr
    }

    var hue by remember(selectedColor) { mutableFloatStateOf(initialHsv[0]) }
    var sat by remember(selectedColor) { mutableFloatStateOf(initialHsv[1]) }
    var value by remember(selectedColor) { mutableFloatStateOf(initialHsv[2]) }

    val hueColors = remember {
        listOf(
            Color.Red,
            Color.Yellow,
            Color.Green,
            Color.Cyan,
            Color.Blue,
            Color.Magenta,
            Color.Red
        )
    }

    fun emit(h: Float, s: Float, v: Float) {
        val intColor = android.graphics.Color.HSVToColor(floatArrayOf(h, s, v))
        onColorChanged(Color(intColor))
    }

    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(10.dp))
            .background(colors.surface)
            .border(1.dp, colors.border, RoundedCornerShape(10.dp))
            .padding(12.dp)
    ) {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier.size(180.dp)
        ) {
            Canvas(
                modifier = Modifier
                    .size(176.dp)
                    .pointerInput(value) {
                        detectTapGestures { offset ->
                            val r = size.width / 2f
                            val dx = offset.x - r
                            val dy = offset.y - r
                            val dist = hypot(dx, dy).coerceAtMost(r)
                            var ang = (atan2(dy.toDouble(), dx.toDouble()) * 180.0 / PI).toFloat()
                            if (ang < 0f) ang += 360f
                            hue = ang
                            sat = (dist / r).coerceIn(0f, 1f)
                            emit(hue, sat, value)
                        }
                    }
                    .pointerInput(value) {
                        detectDragGestures { change, _ ->
                            val r = size.width / 2f
                            val dx = change.position.x - r
                            val dy = change.position.y - r
                            val dist = hypot(dx, dy).coerceAtMost(r)
                            var ang = (atan2(dy.toDouble(), dx.toDouble()) * 180.0 / PI).toFloat()
                            if (ang < 0f) ang += 360f
                            hue = ang
                            sat = (dist / r).coerceIn(0f, 1f)
                            emit(hue, sat, value)
                        }
                    }
            ) {
                val r = size.minDimension / 2f
                val center = Offset(size.width / 2f, size.height / 2f)
                drawCircle(brush = Brush.sweepGradient(hueColors, center), radius = r, center = center)
                drawCircle(
                    brush = Brush.radialGradient(listOf(Color.White, Color.Transparent), center, r),
                    radius = r,
                    center = center
                )
                if (value < 0.99f) {
                    drawCircle(color = Color.Black.copy(alpha = 1f - value), radius = r, center = center)
                }
                val rad = hue * PI / 180.0
                val tx = center.x + (r * sat * cos(rad)).toFloat()
                val ty = center.y + (r * sat * sin(rad)).toFloat()
                drawCircle(color = Color.Black, radius = 8.dp.toPx(), center = Offset(tx, ty), style = Stroke(3.dp.toPx()))
                drawCircle(color = Color.White, radius = 6.dp.toPx(), center = Offset(tx, ty), style = Stroke(2.dp.toPx()))
            }
        }

        Spacer(Modifier.height(6.dp))
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            modifier = Modifier.fillMaxWidth()
        ) {
            Text("Val:", color = colors.secondaryText, fontSize = 12.sp, fontFamily = FontFamily.SansSerif)
            Slider(
                value = value,
                onValueChange = {
                    value = it
                    emit(hue, sat, value)
                },
                valueRange = 0.08f..1f,
                colors = SliderDefaults.colors(thumbColor = colors.accent, activeTrackColor = colors.accent),
                modifier = Modifier.weight(1f)
            )
            Box(
                modifier = Modifier
                    .size(26.dp)
                    .clip(RoundedCornerShape(6.dp))
                    .background(selectedColor)
                    .border(1.dp, colors.border, RoundedCornerShape(6.dp))
            )
            Spacer(Modifier.width(2.dp))
            Box(
                modifier = Modifier
                    .clip(RoundedCornerShape(6.dp))
                    .background(colors.mainBg)
                    .border(1.dp, colors.border, RoundedCornerShape(6.dp))
                    .padding(horizontal = 8.dp, vertical = 4.dp)
            ) {
                Text(
                    text = ThemePalette.toHex(selectedColor),
                    color = colors.primaryText,
                    fontSize = 11.sp,
                    fontFamily = FontFamily.Monospace
                )
            }
        }
    }
}
