package com.beshkan.app.ui.components

import android.graphics.Bitmap
import android.graphics.ImageFormat
import android.graphics.Rect
import android.graphics.YuvImage
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.beshkan.app.engine.ProfileSyncCodec
import com.beshkan.app.ui.BeshkanStrings
import com.beshkan.app.ui.theme.LocalBeshkanColors
import com.beshkan.app.ui.theme.LocalBeshkanFont
import com.google.zxing.BinaryBitmap
import com.google.zxing.DecodeHintType
import com.google.zxing.MultiFormatReader
import com.google.zxing.PlanarYUVLuminanceSource
import com.google.zxing.common.HybridBinarizer
import java.io.ByteArrayOutputStream
import java.util.concurrent.Executors

@Composable
fun QrSyncOverlay(
    strings: BeshkanStrings,
    exportCode: String,
    exportQrBitmap: Bitmap?,
    statusMessage: String,
    statusIsError: Boolean,
    hasCameraPermission: Boolean,
    onRequestCameraPermission: () -> Unit,
    onCopyCode: () -> Unit,
    onSaveJson: () -> Unit,
    onPickQrImage: () -> Unit,
    onImportJson: () -> Unit,
    onApplyCode: (String) -> Unit,
    onDismiss: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    var activeTab by remember { mutableIntStateOf(0) }
    var cameraActive by remember { mutableStateOf(false) }
    var pasteText by remember { mutableStateOf("") }

    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black.copy(alpha = 0.58f))
            .clickable(onClick = onDismiss)
            .padding(18.dp)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(14.dp))
                .background(colors.mainBg)
                .border(1.dp, colors.border, RoundedCornerShape(14.dp))
                .clickable(enabled = false) {}
                .verticalScroll(rememberScrollState())
                .padding(16.dp)
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween,
                modifier = Modifier.fillMaxWidth()
            ) {
                Text(
                    text = strings.syncSection,
                    fontFamily = font,
                    fontWeight = FontWeight.Bold,
                    fontSize = 17.sp,
                    color = colors.primaryText
                )
                ActionPillButton(strings.close, onClick = {
                    cameraActive = false
                    onDismiss()
                })
            }

            Spacer(Modifier.height(10.dp))

            Row(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                modifier = Modifier.fillMaxWidth()
            ) {
                TabChip(
                    label = strings.syncExport,
                    selected = activeTab == 0,
                    onClick = { activeTab = 0; cameraActive = false },
                    modifier = Modifier.weight(1f)
                )
                TabChip(
                    label = strings.syncImport,
                    selected = activeTab == 1,
                    onClick = { activeTab = 1 },
                    modifier = Modifier.weight(1f)
                )
            }

            Spacer(Modifier.height(12.dp))

            if (activeTab == 0) {
                Box(
                    contentAlignment = Alignment.Center,
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.White)
                        .border(1.dp, colors.border, RoundedCornerShape(10.dp))
                        .padding(14.dp)
                ) {
                    if (exportQrBitmap != null) {
                        Image(
                            bitmap = exportQrBitmap.asImageBitmap(),
                            contentDescription = "QR Code",
                            filterQuality = FilterQuality.None,
                            contentScale = ContentScale.Fit,
                            modifier = Modifier.size(210.dp)
                        )
                    } else {
                        Text(strings.qrTooLarge, color = Color.DarkGray, fontFamily = font, fontSize = 12.sp)
                    }
                }
                Spacer(Modifier.height(10.dp))
                Row(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    ActionPillButton(strings.copyCode, onClick = onCopyCode, accent = true, modifier = Modifier.weight(1f))
                    ActionPillButton(strings.exportJson, onClick = onSaveJson, modifier = Modifier.weight(1f))
                }
                Spacer(Modifier.height(8.dp))
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(8.dp))
                        .background(colors.surface)
                        .border(1.dp, colors.border, RoundedCornerShape(8.dp))
                        .padding(8.dp)
                ) {
                    Text(
                        text = exportCode.take(120) + if (exportCode.length > 120) "…" else "",
                        color = colors.secondaryText,
                        fontFamily = FontFamily.Monospace,
                        fontSize = 10.sp
                    )
                }
            } else {
                Row(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    ActionPillButton(
                        label = if (cameraActive) strings.stopCamera else strings.scanCamera,
                        onClick = {
                            if (cameraActive) {
                                cameraActive = false
                            } else if (hasCameraPermission) {
                                cameraActive = true
                            } else {
                                onRequestCameraPermission()
                            }
                        },
                        accent = true,
                        modifier = Modifier.weight(1f)
                    )
                    ActionPillButton(strings.pickQrImage, onClick = onPickQrImage, modifier = Modifier.weight(1f))
                }

                Spacer(Modifier.height(8.dp))
                ActionPillButton(strings.importJson, onClick = onImportJson, modifier = Modifier.fillMaxWidth())

                if (cameraActive && hasCameraPermission) {
                    Spacer(Modifier.height(10.dp))
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(220.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .border(2.dp, colors.accent, RoundedCornerShape(10.dp))
                    ) {
                        QrCameraPreview(
                            onQrDetected = { raw ->
                                cameraActive = false
                                pasteText = raw
                                onApplyCode(raw)
                            }
                        )
                    }
                }

                Spacer(Modifier.height(10.dp))
                OutlinedTextField(
                    value = pasteText,
                    onValueChange = { pasteText = it },
                    placeholder = { Text(strings.pasteCodeHint, fontFamily = font, fontSize = 12.sp, color = colors.secondaryText) },
                    maxLines = 4,
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedTextColor = colors.primaryText,
                        unfocusedTextColor = colors.primaryText,
                        focusedBorderColor = colors.accent,
                        unfocusedBorderColor = colors.border,
                        focusedContainerColor = colors.surface,
                        unfocusedContainerColor = colors.surface
                    ),
                    modifier = Modifier.fillMaxWidth()
                )
                Spacer(Modifier.height(8.dp))
                ActionPillButton(
                    label = strings.applyCode,
                    onClick = { onApplyCode(pasteText) },
                    accent = true,
                    modifier = Modifier.fillMaxWidth()
                )
            }

            if (statusMessage.isNotBlank()) {
                Spacer(Modifier.height(10.dp))
                Text(
                    text = statusMessage,
                    fontFamily = font,
                    fontSize = 12.sp,
                    color = if (statusIsError) colors.statusFail else colors.statusOk
                )
            }
        }
    }
}

@Composable
private fun TabChip(label: String, selected: Boolean, onClick: () -> Unit, modifier: Modifier = Modifier) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .clip(RoundedCornerShape(8.dp))
            .background(if (selected) colors.navSelectedBg else colors.surface)
            .border(if (selected) 1.5.dp else 1.dp, if (selected) colors.accent else colors.border, RoundedCornerShape(8.dp))
            .clickable(onClick = onClick)
            .padding(vertical = 8.dp, horizontal = 8.dp)
    ) {
        Text(
            text = label,
            fontFamily = font,
            fontSize = 12.sp,
            fontWeight = if (selected) FontWeight.Bold else FontWeight.Normal,
            color = if (selected) colors.accent else colors.primaryText
        )
    }
}

@Composable
fun ActionPillButton(
    label: String,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    accent: Boolean = false
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .clip(RoundedCornerShape(8.dp))
            .background(if (accent) colors.accent else colors.surface)
            .border(1.dp, if (accent) colors.accent else colors.border, RoundedCornerShape(8.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 12.dp, vertical = 8.dp)
    ) {
        Text(
            text = label,
            fontFamily = font,
            fontSize = 12.sp,
            color = if (accent) Color.White else colors.primaryText
        )
    }
}

@Composable
private fun QrCameraPreview(onQrDetected: (String) -> Unit) {
    val context = LocalContext.current
    val lifecycleOwner = LocalLifecycleOwner.current
    val analyzerExecutor = remember { Executors.newSingleThreadExecutor() }
    val reader = remember {
        MultiFormatReader().apply {
            setHints(mapOf(DecodeHintType.TRY_HARDER to true))
        }
    }
    var found by remember { mutableStateOf(false) }

    DisposableEffect(Unit) {
        onDispose {
            analyzerExecutor.shutdown()
        }
    }

    AndroidView(
        factory = { ctx ->
            val previewView = PreviewView(ctx)
            val future = ProcessCameraProvider.getInstance(ctx)
            future.addListener({
                val provider = future.get()
                val preview = Preview.Builder().build().also {
                    it.setSurfaceProvider(previewView.surfaceProvider)
                }
                val analysis = ImageAnalysis.Builder()
                    .setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST)
                    .build()
                analysis.setAnalyzer(analyzerExecutor) { image ->
                    try {
                        if (found) return@setAnalyzer
                        val plane = image.planes.firstOrNull() ?: return@setAnalyzer
                        val buffer = plane.buffer
                        val data = ByteArray(buffer.remaining())
                        buffer.get(data)
                        val w = image.width
                        val h = image.height
                        val source = PlanarYUVLuminanceSource(data, w, h, 0, 0, w, h, false)
                        val bitmap = BinaryBitmap(HybridBinarizer(source))
                        val res = try {
                            reader.decodeWithState(bitmap)
                        } catch (_: Exception) {
                            null
                        } finally {
                            reader.reset()
                        }
                        val text = res?.text
                        if (!text.isNullOrBlank() && ProfileSyncCodec.decode(text) != null) {
                            found = true
                            ContextCompat.getMainExecutor(context).execute {
                                onQrDetected(text)
                            }
                        }
                    } finally {
                        image.close()
                    }
                }
                try {
                    provider.unbindAll()
                    provider.bindToLifecycle(lifecycleOwner, CameraSelector.DEFAULT_BACK_CAMERA, preview, analysis)
                } catch (_: Exception) {
                }
            }, ContextCompat.getMainExecutor(ctx))
            previewView
        },
        modifier = Modifier.fillMaxSize()
    )
}
