package com.cadfast.pro

import java.net.URI
import java.util.Locale

/** Keep a privileged WebView on its bundled app origin; never fall back to the network. */
internal object LocalWebPolicy {
    private const val HOST = "appassets.androidplatform.net"
    private const val ENTRY = "/assets/web/index.html"
    private val tokenPattern = Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")

    private fun localUri(value: String): URI? {
        val uri = try { URI(value) } catch (_: Exception) { return null }
        if (uri.scheme?.lowercase(Locale.ROOT) != "https" ||
            uri.host?.lowercase(Locale.ROOT) != HOST ||
            uri.rawUserInfo != null || uri.port !in listOf(-1, 443)) return null
        val path = uri.path ?: return null
        if (path.any { it == '\\' || it.isISOControl() } ||
            path.split('/').any { it == "." || it == ".." }) return null
        return uri
    }

    fun allowNavigation(value: String, mainFrame: Boolean): Boolean =
        mainFrame && localUri(value)?.path == ENTRY

    fun isBundledAsset(value: String): Boolean =
        localUri(value)?.path?.startsWith("/assets/web/") == true

    // Embedded raster/SVG images, local object URLs and fonts are rendered without network I/O.
    fun isInlineResource(value: String): Boolean {
        val lower = value.lowercase(Locale.ROOT)
        return lower.startsWith("data:image/") || lower.startsWith("data:font/") ||
            lower.startsWith("data:application/font-") ||
            value.startsWith("blob:https://$HOST/")
    }

    fun nativeFileToken(value: String): String? {
        val uri = localUri(value) ?: return null
        if (uri.rawQuery != null || uri.rawFragment != null) return null
        val path = uri.rawPath ?: return null
        if (!path.startsWith("/native-file/")) return null
        return path.removePrefix("/native-file/").takeIf { tokenPattern.matches(it) }
    }

    fun allowIncomingContent(value: String): Boolean {
        val uri = try { URI(value) } catch (_: Exception) { return false }
        return uri.scheme == "content" && !uri.rawAuthority.isNullOrBlank() && uri.rawFragment == null
    }
}
