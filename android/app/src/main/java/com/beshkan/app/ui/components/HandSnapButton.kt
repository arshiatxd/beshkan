package com.beshkan.app.ui.components

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.CubicBezierEasing
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ColorFilter
import androidx.compose.ui.graphics.ColorMatrix
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.dp
import com.beshkan.app.R
import com.beshkan.app.model.ConnectionPhase
import com.beshkan.app.ui.theme.LocalBeshkanColors
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

@Composable
fun HandSnapButton(
    phase: ConnectionPhase,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    val colors = LocalBeshkanColors.current
    val interaction = remember { MutableInteractionSource() }
    val pressed by interaction.collectIsPressedAsState()
    val pressScale by animateFloatAsState(
        targetValue = if (pressed) 0.94f else 1f,
        animationSpec = spring(dampingRatio = 0.6f, stiffness = 500f),
        label = "handScale"
    )

    val frames = remember {
        listOf(
            R.drawable.snap_frame_0,
            R.drawable.snap_frame_1,
            R.drawable.snap_frame_2,
            R.drawable.snap_frame_3,
            R.drawable.snap_frame_4,
            R.drawable.snap_frame_5
        )
    }

    var frameIndex by remember { mutableIntStateOf(0) }
    val tiltDeg = remember { Animatable(0f) }
    val liftDp = remember { Animatable(0f) }
    val shakeX = remember { Animatable(0f) }
    val waveProgress = remember { Animatable(0f) }

    LaunchedEffect(phase) {
        tiltDeg.snapTo(0f)
        liftDp.snapTo(0f)
        shakeX.snapTo(0f)
        waveProgress.snapTo(0f)

        when (phase) {
            ConnectionPhase.DISCONNECTED -> {
                frameIndex = 0
                while (isActive) {
                    liftDp.animateTo(-3.5f, tween(1800, easing = FastOutSlowInEasing))
                    liftDp.animateTo(3.5f, tween(1800, easing = FastOutSlowInEasing))
                }
            }
            ConnectionPhase.CONNECTING -> {
                val frameDurations = longArrayOf(340L, 190L, 175L, 175L, 175L, 285L)
                while (isActive) {
                    val tiltJob = launch {
                        tiltDeg.animateTo(-4.8f, tween(300, easing = CubicBezierEasing(0.4f, 0f, 0.2f, 1f)))
                        tiltDeg.animateTo(3.2f, tween(120, easing = CubicBezierEasing(0.2f, 0.8f, 0.2f, 1f)))
                        tiltDeg.animateTo(0f, tween(680, easing = CubicBezierEasing(0.4f, 0f, 0.2f, 1f)))
                    }
                    val liftJob = launch {
                        liftDp.animateTo(3.5f, tween(300, easing = CubicBezierEasing(0.4f, 0f, 0.2f, 1f)))
                        liftDp.animateTo(-5.0f, tween(120, easing = CubicBezierEasing(0.2f, 0.8f, 0.2f, 1f)))
                        liftDp.animateTo(0f, tween(680, easing = CubicBezierEasing(0.4f, 0f, 0.2f, 1f)))
                    }
                    for (i in frameDurations.indices) {
                        frameIndex = i
                        delay(frameDurations[i])
                    }
                    tiltJob.join()
                    liftJob.join()
                }
            }
            ConnectionPhase.CONNECTED -> {
                frameIndex = 5
                launch {
                    tiltDeg.snapTo(-3.5f)
                    tiltDeg.animateTo(0f, tween(220, easing = FastOutSlowInEasing))
                }
                launch {
                    liftDp.snapTo(-5f)
                    liftDp.animateTo(0f, tween(220, easing = FastOutSlowInEasing))
                }
                launch {
                    waveProgress.snapTo(0.01f)
                    waveProgress.animateTo(1f, tween(650, easing = FastOutSlowInEasing))
                    waveProgress.snapTo(0f)
                }
            }
            ConnectionPhase.FAILED -> {
                frameIndex = 0
                val steps = listOf(-8f, 8f, -6f, 6f, -3f, 3f, 0f)
                launch {
                    waveProgress.snapTo(0.01f)
                    waveProgress.animateTo(1f, tween(550, easing = FastOutSlowInEasing))
                    waveProgress.snapTo(0f)
                }
                for (target in steps) {
                    shakeX.animateTo(target, tween(75))
                }
            }
        }
    }

    val pulseTransition = rememberInfiniteTransition(label = "haloPulse")
    val pulse by pulseTransition.animateFloat(
        initialValue = 0.95f,
        targetValue = 1.06f,
        animationSpec = infiniteRepeatable(
            animation = tween(1050, easing = FastOutSlowInEasing),
            repeatMode = RepeatMode.Reverse
        ),
        label = "pulse"
    )

    val isConnected = phase == ConnectionPhase.CONNECTED
    val isConnecting = phase == ConnectionPhase.CONNECTING
    val isFailed = phase == ConnectionPhase.FAILED

    val outerHalo = when {
        isConnected -> Color(0xFFF3D59B)
        isConnecting -> Color(0xFFFDE68A)
        isFailed -> Color(0xFFFECACA)
        colors.isDark -> Color(0xFF283040)
        else -> Color(0xFFE3E0D1)
    }
    val innerHalo = when {
        isConnected -> Color(0xFFBCCF9B)
        isConnecting -> Color(0xFFFCD34D).copy(alpha = 0.55f)
        isFailed -> Color(0xFFF87171).copy(alpha = 0.45f)
        colors.isDark -> Color(0xFF333D52)
        else -> Color(0xFFD5D2C3)
    }

    val haloScale = if (isConnecting || isConnected) pulse else 1f
    val discColor = if (colors.isDark) colors.surface else Color(0xFFF5F4EE)
    val handFilter = remember(colors.handSkin, colors.isDark) {
        if (colors.handSkin == Color.White && !colors.isDark) {
            null
        } else {
            val sr = colors.handSkin.red
            val sg = colors.handSkin.green
            val sb = colors.handSkin.blue
            val m = ColorMatrix(
                floatArrayOf(
                    sr, 0f, 0f, 0f, 0f,
                    0f, sg, 0f, 0f, 0f,
                    0f, 0f, sb, 0f, 0f,
                    0f, 0f, 0f, 1f, 0f
                )
            )
            ColorFilter.colorMatrix(m)
        }
    }

    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .size(216.dp)
            .scale(pressScale)
            .clickable(
                interactionSource = interaction,
                indication = null,
                onClick = onClick
            )
    ) {
        Canvas(
            modifier = Modifier
                .size(216.dp)
                .scale(haloScale)
        ) {
            drawCircle(color = outerHalo, radius = size.minDimension * 0.50f)
            drawCircle(color = innerHalo, radius = size.minDimension * 0.43f)
        }

        if (waveProgress.value > 0f) {
            val wp = waveProgress.value
            val waveColor = if (isFailed) colors.statusFail else Color(0xFFF59E0B)
            Canvas(modifier = Modifier.size(216.dp)) {
                drawCircle(
                    color = waveColor.copy(alpha = (1f - wp) * 0.75f),
                    radius = size.minDimension * (0.36f + wp * 0.16f),
                    style = Stroke(width = (3.dp.toPx()) * (1f - wp * 0.5f))
                )
            }
        }

        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .size(162.dp)
                .shadow(elevation = 10.dp, shape = CircleShape, clip = false)
                .clip(CircleShape)
                .background(discColor)
        ) {
            val resId = if (isConnected) R.drawable.beshkan_hand_logo else frames[frameIndex]
            Image(
                painter = painterResource(resId),
                contentDescription = "Beshkan",
                contentScale = ContentScale.Fit,
                alignment = Alignment.Center,
                colorFilter = handFilter,
                modifier = Modifier
                    .size(116.dp)
                    .graphicsLayer {
                        translationX = shakeX.value.dp.toPx()
                        translationY = liftDp.value.dp.toPx()
                        rotationZ = tiltDeg.value
                    }
            )
        }
    }
}
