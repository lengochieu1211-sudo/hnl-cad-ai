package com.cadfast.pro

import org.junit.Assert.*
import org.junit.Test

class LocalWebPolicyTest {
    private val origin = "https://appassets.androidplatform.net"
    private val token = "12345678-1234-1234-1234-123456789abc"

    @Test fun bundledMainEntryAndRendererRecoveryAllowed() {
        assertTrue(LocalWebPolicy.allowNavigation("$origin/assets/web/index.html", true))
        assertTrue(LocalWebPolicy.allowNavigation("$origin/assets/web/index.html?viewer-recovery=crash", true))
        assertFalse(LocalWebPolicy.allowNavigation("$origin/assets/web/index.html", false))
        assertFalse(LocalWebPolicy.allowNavigation("$origin/assets/web/assets/file.js", true))
    }

    @Test fun externalOriginsAndUserInfoRejected() {
        for (url in listOf("http://appassets.androidplatform.net/assets/web/index.html",
            "https://appassets.androidplatform.net.evil.invalid/assets/web/index.html",
            "https://evil.invalid/assets/web/index.html",
            "https://user@appassets.androidplatform.net/assets/web/index.html",
            "https://appassets.androidplatform.net:444/assets/web/index.html",
            "file:///data/local/tmp/index.html", "content://provider/file", "javascript:alert(1)")) {
            assertFalse(url, LocalWebPolicy.allowNavigation(url, true))
            assertFalse(url, LocalWebPolicy.isBundledAsset(url))
        }
    }

    @Test fun localAssetsAllowedAndTraversalRejected() {
        for (url in listOf("$origin/assets/web/assets/index.js", "$origin/assets/web/wasm/web-ifc.wasm",
            "$origin/assets/web/logo.png", "$origin/assets/web/assets/font.ttf")) {
            assertTrue(url, LocalWebPolicy.isBundledAsset(url))
        }
        for (url in listOf("$origin/assets/web/../../private", "$origin/assets/web/%2e%2e/private",
            "$origin/assets/web/%5cprivate", "$origin/assets/other/index.html", "$origin/assets/web2/file")) {
            assertFalse(url, LocalWebPolicy.isBundledAsset(url))
        }
    }

    @Test fun onlyExactNativeTokenPathAccepted() {
        assertEquals(token, LocalWebPolicy.nativeFileToken("$origin/native-file/$token"))
        assertNull(LocalWebPolicy.nativeFileToken("$origin/native-file/$token?replay=1"))
        assertNull(LocalWebPolicy.nativeFileToken("$origin/native-file/$token#fragment"))
        assertNull(LocalWebPolicy.nativeFileToken("$origin/native-file/$token/extra"))
        assertNull(LocalWebPolicy.nativeFileToken("$origin/native-file/not-a-uuid"))
        assertNull(LocalWebPolicy.nativeFileToken("https://evil.invalid/native-file/$token"))
        assertFalse(LocalWebPolicy.allowNavigation("$origin/native-file/$token", true))
    }

    @Test fun allowLocalInlineImageAndFontResourcesOnly() {
        assertTrue(LocalWebPolicy.isInlineResource("data:image/png;base64,AA"))
        assertTrue(LocalWebPolicy.isInlineResource("data:font/woff2;base64,AA"))
        assertTrue(LocalWebPolicy.isInlineResource("blob:$origin/$token"))
        assertFalse(LocalWebPolicy.isInlineResource("blob:https://evil.invalid/$token"))
        assertFalse(LocalWebPolicy.isInlineResource("data:text/html,content"))
        assertFalse(LocalWebPolicy.allowNavigation("data:image/png;base64,AA", true))
    }

    @Test fun incomingIntentsRequireContentProvider() {
        assertTrue(LocalWebPolicy.allowIncomingContent("content://com.android.providers.downloads.documents/document/42"))
        assertTrue(LocalWebPolicy.allowIncomingContent("content://provider/file/B%E1%BA%A3n%20v%E1%BA%BD.dwg"))
        for (uri in listOf("file:///data/user/0/com.cadfast.pro/private", "https://example.invalid/file.dwg",
            "content:/no-authority", "content://provider/file#fragment", "javascript:alert(1)")) {
            assertFalse(uri, LocalWebPolicy.allowIncomingContent(uri))
        }
    }
}
