// 테마: 자동 · 심플 라이트 · 심플 다크 (중립 색 + 앱 색 하나). NowKit/Themes 의 공용 코드에서 필요한 것만 남긴 것
//   Application 에서 한 번  NowThemes.init(ctx, light, dark)   화면에서  NowLook { ... LocalLook.current ... }   설정에서  ThemeSettings()
package com.namulabs.theme

import android.app.Activity
import android.content.Context
import android.content.SharedPreferences
import android.content.res.Configuration
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

internal fun rgb(c: Int) = Color(0xFF000000.toInt() or c)

/** 화면이 쓰는 역할 색과 모양 */
@Immutable
class Look(
    val id: String, val dark: Boolean, val window: Color, val surface: Color, val surface2: Color, val line: Color, val ctl: Color, val text: Color, val sub: Color,
    val accent: Color, val onAccent: Color, val accent2: Color, val marker: Color, val good: Color, val warn: Color, val danger: Color,
) {
    /** 공용 부품(NowUi)이 묻는 값. 이 앱은 심플 모양만 씀 */
    val claude get() = false; val plus get() = false; val simple get() = true; val dens get() = 1f
    val cardRadius: Dp get() = 16.dp; val btnRadius: Dp get() = 11.dp
    val card get() = RoundedCornerShape(cardRadius); val btn get() = RoundedCornerShape(btnRadius)
    val fill: Brush get() = SolidColor(accent); val serif: FontFamily? get() = null
    val onDanger: Color get() = if (Clr.contrast(danger.toArgb() and 0xFFFFFF, onAccent.toArgb() and 0xFFFFFF) >= 4.5) onAccent else if (Clr.isLight(danger.toArgb() and 0xFFFFFF)) Color(0xFF18100E) else Color.White

    companion object {
        /** 심플 테마: 중립 색 + 앱 색 하나. 앱이 이미 쓰던 값이 따로 있으면 그대로 넘긴다 */
        fun simple(dark: Boolean, accent: Int, onAccent: Int = if (dark) 0x101114 else 0xFFFFFF, sub: Int = if (dark) 0x9A9CAA else 0x6A6F7E, marker: Int? = null, good: Int = if (dark) 0x46D17E else 0x23813A, warn: Int = if (dark) 0xFFC14D else 0x9A6400, danger: Int = if (dark) 0xFF6B6B else 0xCB3A3A) =
            if (dark) Look("dark", true, rgb(0x111215), rgb(0x1B1C21), rgb(0x24262D), rgb(0x2E3038), rgb(0x767A88), rgb(0xECECF1), rgb(sub), rgb(accent), rgb(onAccent), rgb(accent), rgb(marker ?: Clr.mix(0x1B1C21, accent, 0.26)), rgb(good), rgb(warn), rgb(danger))
            else Look("light", false, rgb(0xF5F6FA), rgb(0xFFFFFF), rgb(0xF0F1F6), rgb(0xE3E5EC), rgb(0x8A90A0), rgb(0x15171C), rgb(sub), rgb(accent), rgb(onAccent), rgb(accent), rgb(marker ?: Clr.mix(0xFFFFFF, accent, 0.16)), rgb(good), rgb(warn), rgb(danger))
    }
}

val LocalLook = staticCompositionLocalOf { Look.simple(true, 0x7C5CFF) }

/** 고른 테마 보관 */
object NowThemes {
    private var sp: SharedPreferences? = null
    private var light = Look.simple(false, 0x5B5BF0); private var dark = Look.simple(true, 0x7C5CFF)
    /** auto · light · dark */
    var id by mutableStateOf("auto"); private set
    val ALL = listOf("auto", "light", "dark")
    fun init(ctx: Context, light: Look, dark: Look) {
        this.light = light; this.dark = dark; val s = ctx.applicationContext.getSharedPreferences("now_theme", Context.MODE_PRIVATE); sp = s; id = s.getString("theme", null)?.takeIf { it in ALL } ?: "auto"
    }
    fun choose(v: String) { id = if (v in ALL) v else "auto"; sp?.edit()?.putString("theme", id)?.apply() }
    fun look(systemDark: Boolean) = if (if (id == "auto") systemDark else id == "dark") dark else light
    /** Compose 밖(부팅 애니메이션)에서 */
    fun isDark(ctx: Context) = look((ctx.resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES).dark
    /** 애니메이션 꺼짐 (기기 설정) */
    fun still(ctx: Context) = runCatching { Settings.Global.getFloat(ctx.contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) }.getOrDefault(1f) == 0f
}

/** Material 색으로 옮기기 (Material 부품도 테마를 따르게) */
fun Look.scheme(): ColorScheme = (if (dark) darkColorScheme() else lightColorScheme()).copy(
    primary = accent, onPrimary = onAccent, primaryContainer = marker, onPrimaryContainer = text, inversePrimary = accent, secondary = accent2, onSecondary = window, secondaryContainer = marker, onSecondaryContainer = text, tertiary = accent2, onTertiary = window, tertiaryContainer = surface2, onTertiaryContainer = text,
    background = window, onBackground = text, surface = window, onSurface = text, surfaceVariant = surface2, onSurfaceVariant = sub, surfaceTint = Color.Transparent, inverseSurface = text, inverseOnSurface = window, error = danger, onError = onDanger, errorContainer = surface2, onErrorContainer = danger,
    outline = ctl, outlineVariant = line, surfaceBright = surface, surfaceDim = window, surfaceContainerLowest = window, surfaceContainerLow = surface, surfaceContainer = surface, surfaceContainerHigh = surface, surfaceContainerHighest = surface2)

@Composable
fun WithLook(look: Look, content: @Composable () -> Unit) = CompositionLocalProvider(LocalLook provides look) { MaterialTheme(look.scheme()) { CompositionLocalProvider(LocalContentColor provides look.text, content = content) } }

/** 앱 맨 바깥 */
@Composable
fun NowLook(content: @Composable () -> Unit) {
    val look = NowThemes.look(isSystemInDarkTheme()); val act = LocalContext.current as? Activity
    DisposableEffect(look.dark, look.window) {
        if (act is ComponentActivity) { val s = SystemBarStyle.auto(android.graphics.Color.TRANSPARENT, android.graphics.Color.TRANSPARENT) { look.dark }; act.enableEdgeToEdge(s, s) }
        act?.window?.decorView?.setBackgroundColor(look.window.toArgb()); onDispose { }
    }
    WithLook(look, content)
}

/** 창 폭 등급: 기기 종류나 방향이 아니라 지금 창의 크기로 (화면 나누기 · 접는 폰 · 자유 창) */
enum class Wide { COMPACT, MEDIUM, EXPANDED }
@Composable @ReadOnlyComposable fun wide(): Wide = LocalConfiguration.current.screenWidthDp.let { if (it < 600) Wide.COMPACT else if (it < 840) Wide.MEDIUM else Wide.EXPANDED }
@Composable fun still(): Boolean { val c = LocalContext.current; return remember { NowThemes.still(c) } }
