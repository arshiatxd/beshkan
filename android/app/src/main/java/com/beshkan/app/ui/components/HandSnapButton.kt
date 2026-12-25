package com.beshkan.app.ui.components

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
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.dp
import com.beshkan.app.R
import com.beshkan.app.model.ConnectionPhase
import com.beshkan.app.ui.theme.LocalBeshkanColors
import kotlinx.coroutines.delay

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
    LaunchedEffect(phase) {
        if (phase == ConnectionPhase.CONNECTED) {
            for (i in 0..5) {
                frameIndex = i
                delay(42L)
            }
            frameIndex = 5
        } else {
            frameIndex = 0
        }
    }

    val pulseTransition = rememberInfiniteTransition(label = "haloPulse")
    val pulse by pulseTransition.animateFloat(
        initialValue = 0.96f,
        targetValue = 1.05f,
        animationSpec = infiniteRepeatable(
            animation = tween(1100, easing = FastOutSlowInEasing),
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

    val haloScale = if (isConnecting) pulse else 1f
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

        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .size(162.dp)
                .shadow(elevation = 10.dp, shape = CircleShape, clip = false)
                .clip(CircleShape)
                .background(discColor)
        ) {
            if (isConnected) {
                Image(
                    painter = painterResource(R.drawable.beshkan_hand_logo),
                    contentDescription = "Beshkan",
                    contentScale = ContentScale.Fit,
                    colorFilter = handFilter,
                    modifier = Modifier.size(116.dp)
                )
            } else {
                Image(
                    painter = painterResource(frames[frameIndex]),
                    contentDescription = "Beshkan",
                    contentScale = ContentScale.Fit,
                    colorFilter = handFilter,
                    modifier = Modifier.size(108.dp)
                )
            }
        }
    }
}
