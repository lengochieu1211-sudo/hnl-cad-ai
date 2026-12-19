package com.cadfast.pro

import android.annotation.SuppressLint
import android.content.Intent
import android.graphics.Color
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.OpenableColumns
import android.util.Base64
import android.webkit.ConsoleMessage
import android.webkit.JavascriptInterface
import android.webkit.RenderProcessGoneDetail
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout
import android.widget.Toast
import androidx.activity.OnBackPressedCallback
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.FileProvider
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.webkit.WebViewAssetLoader
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

class MainActivity : AppCompatActivity() {

    private lateinit var rootContainer: FrameLayout
    private lateinit var webView: WebView
    private var pendingIncomingUri: Uri? = null
    private var pendingSaveBytes: ByteArray? = null
    private var lastBackExitTap: Long = 0L
    // Zero-copy binary file streaming registry (token -> ContentResolver Uri)
    private val streamedUris = ConcurrentHashMap<String, Uri>()

    private val openFileLauncher =
        registerForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
            if (uri != null) {
                deliverUriToWeb(uri)
            }
        }

    private val createFileLauncher =
        registerForActivityResult(ActivityResultContracts.CreateDocument("*/*")) { uri ->
            val bytes = pendingSaveBytes
            pendingSaveBytes = null
            if (uri != null && bytes != null) {
                Thread {
                    try {
                        contentResolver.openOutputStream(uri)?.use { out ->
                            out.write(bytes)
                            out.flush()
                        }
                        runOnUiThread {
                            Toast.makeText(this, "Đã lưu tệp thành công!", Toast.LENGTH_SHORT).show()
                        }
                    } catch (e: Exception) {
                        runOnUiThread {
                            Toast.makeText(this, "Lỗi lưu tệp: ${e.message}", Toast.LENGTH_LONG).show()
                        }
                    }
                }.start()
            }
        }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        // If the app is already open in the background and user taps the launcher icon, resume existing instance!
        if (!isTaskRoot && intent?.hasCategory(Intent.CATEGORY_LAUNCHER) == true && intent?.action == Intent.ACTION_MAIN) {
            finish()
            return
        }

        val bgColor = Color.parseColor("#0F141B")
        WindowCompat.setDecorFitsSystemWindows(window, false)
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.VANILLA_ICE_CREAM) {
            @Suppress("DEPRECATION")
            window.statusBarColor = bgColor
            @Suppress("DEPRECATION")
            window.navigationBarColor = bgColor
        }
        WindowCompat.getInsetsController(window, window.decorView).apply {
            isAppearanceLightStatusBars = false
            isAppearanceLightNavigationBars = false
        }

        rootContainer = FrameLayout(this).apply {
            setBackgroundColor(bgColor)
        }
        setContentView(rootContainer)

        // Ensure Android 15 (API 35) Edge-to-Edge status bar, notch, gesture bar, and soft keyboard never overlap UI
        ViewCompat.setOnApplyWindowInsetsListener(rootContainer) { view, insets ->
            val bars = insets.getInsets(
                WindowInsetsCompat.Type.systemBars() or
                    WindowInsetsCompat.Type.displayCutout() or
                    WindowInsetsCompat.Type.ime()
            )
            view.setPadding(bars.left, bars.top, bars.right, bars.bottom)
            WindowInsetsCompat.CONSUMED
        }

        setupWebView()
        handleIntent(intent)
        webView.loadUrl("https://appassets.androidplatform.net/assets/web/index.html")

        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                webView.evaluateJavascript("(function(){ return Boolean(window.__onAndroidBackPressed && window.__onAndroidBackPressed()); })()") { result ->
                    if (result == "true") {
                        return@evaluateJavascript
                    }
                    val now = System.currentTimeMillis()
                    if (now - lastBackExitTap < 2000L) {
                        finish()
                    } else {
                        lastBackExitTap = now
                        Toast.makeText(this@MainActivity, "Nhấn Quay lại lần nữa để thoát", Toast.LENGTH_SHORT).show()
                    }
                }
            }
        })
    }

    @SuppressLint("SetJavaScriptEnabled")
    private fun setupWebView() {
        val bgColor = Color.parseColor("#0F141B")
        webView = WebView(this).apply {
            setBackgroundColor(bgColor)
            layoutParams = FrameLayout.LayoutParams(
                FrameLayout.LayoutParams.MATCH_PARENT,
                FrameLayout.LayoutParams.MATCH_PARENT
            )
        }
        rootContainer.removeAllViews()
        rootContainer.addView(webView)

        val assetsHandler = WebViewAssetLoader.AssetsPathHandler(this)
        val wasmAwareHandler = WebViewAssetLoader.PathHandler { path ->
            val response = assetsHandler.handle(path)
            if (response != null) {
                when {
                    path.endsWith(".wasm", ignoreCase = true) -> response.mimeType = "application/wasm"
                    path.endsWith(".ttf", ignoreCase = true) -> response.mimeType = "font/ttf"
                    path.endsWith(".woff2", ignoreCase = true) -> response.mimeType = "font/woff2"
                    path.endsWith(".mjs", ignoreCase = true) || path.endsWith(".js", ignoreCase = true) ->
                        response.mimeType = "application/javascript"
                    path.endsWith(".css", ignoreCase = true) -> response.mimeType = "text/css"
                }
            }
            response
        }

        val assetLoader = WebViewAssetLoader.Builder()
            .addPathHandler("/assets/", wasmAwareHandler)
            .build()

        webView.settings.apply {
            javaScriptEnabled = true
            domStorageEnabled = true
            allowFileAccess = false
            allowContentAccess = true
            useWideViewPort = true
            loadWithOverviewMode = true
            setSupportZoom(false)
            builtInZoomControls = false
            displayZoomControls = false
            mixedContentMode = WebSettings.MIXED_CONTENT_NEVER_ALLOW
            mediaPlaybackRequiresUserGesture = false
        }

        webView.webViewClient = object : WebViewClient() {
            override fun shouldInterceptRequest(
                view: WebView,
                request: WebResourceRequest
            ): WebResourceResponse? {
                val url = request.url
                if (url.host == "appassets.androidplatform.net") {
                    val path = url.path ?: ""
                    if (path.startsWith("/native-file/")) {
                        val token = path.removePrefix("/native-file/")
                        val targetUri = streamedUris[token]
                        if (targetUri != null) {
                            try {
                                val inputStream = contentResolver.openInputStream(targetUri)
                                if (inputStream != null) {
                                    return WebResourceResponse(
                                        "application/octet-stream",
                                        null,
                                        200,
                                        "OK",
                                        mapOf(
                                            "Access-Control-Allow-Origin" to "*",
                                            "Cache-Control" to "no-store"
                                        ),
                                        inputStream
                                    )
                                }
                            } catch (_: Exception) {
                            }
                        }
                    }
                }
                return assetLoader.shouldInterceptRequest(url)
            }

            override fun onRenderProcessGone(
                view: WebView,
                detail: RenderProcessGoneDetail
            ): Boolean {
                // Gracefully recover WebView if Android kills GPU process under low memory
                runOnUiThread {
                    Toast.makeText(
                        this@MainActivity,
                        "Bộ nhớ đồ họa vừa được làm mới, đang khôi phục bản vẽ...",
                        Toast.LENGTH_SHORT
                    ).show()
                    setupWebView()
                    webView.loadUrl("https://appassets.androidplatform.net/assets/web/index.html")
                }
                return true
            }
        }

        webView.webChromeClient = object : WebChromeClient() {
            override fun onConsoleMessage(consoleMessage: ConsoleMessage): Boolean = true
        }

        webView.addJavascriptInterface(NativeBridge(), "AndroidBridge")
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        handleIntent(intent)
        pendingIncomingUri?.let { uri ->
            pendingIncomingUri = null
            deliverUriToWeb(uri)
        }
    }

    private fun handleIntent(intent: Intent?) {
        if (intent == null) return
        val uri: Uri? = when (intent.action) {
            Intent.ACTION_VIEW -> intent.data
            Intent.ACTION_SEND -> {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    intent.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java)
                } else {
                    @Suppress("DEPRECATION")
                    intent.getParcelableExtra(Intent.EXTRA_STREAM)
                }
            }
            else -> null
        }
        if (uri != null) {
            pendingIncomingUri = uri
        }
    }

    private fun resolveDisplayName(uri: Uri): String {
        try {
            contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c ->
                if (c.moveToFirst()) {
                    val idx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                    if (idx >= 0) {
                        val name = c.getString(idx)
                        if (!name.isNullOrBlank()) return name
                    }
                }
            }
        } catch (_: Exception) {
        }
        return uri.lastPathSegment?.substringAfterLast('/') ?: "drawing.dwg"
    }

    private fun deliverUriToWeb(uri: Uri) {
        Thread {
            try {
                val fileName = resolveDisplayName(uri)
                // Keep registry bounded to the latest 3 URIs
                if (streamedUris.size >= 3) {
                    streamedUris.clear()
                }
                val token = UUID.randomUUID().toString()
                streamedUris[token] = uri

                val fileUrl = "https://appassets.androidplatform.net/native-file/$token"
                val escapedName = JSONObject.quote(fileName)
                val escapedUrl = JSONObject.quote(fileUrl)
                val js = "window.__onAndroidFileUrl && window.__onAndroidFileUrl($escapedName, $escapedUrl);"
                runOnUiThread {
                    webView.evaluateJavascript(js, null)
                }
            } catch (e: Exception) {
                runOnUiThread {
                    Toast.makeText(this, "Lỗi mở tệp: ${e.message}", Toast.LENGTH_LONG).show()
                }
            }
        }.start()
    }

    inner class NativeBridge {
        @JavascriptInterface
        fun openFilePicker() {
            runOnUiThread {
                openFileLauncher.launch(arrayOf("*/*"))
            }
        }

        @JavascriptInterface
        fun checkPendingIntentFile() {
            val uri = pendingIncomingUri
            if (uri != null) {
                pendingIncomingUri = null
                deliverUriToWeb(uri)
            }
        }

        @JavascriptInterface
        @Suppress("UNUSED_PARAMETER")
        fun saveFileBase64(filename: String, mimeType: String, base64Data: String) {
            try {
                val bytes = Base64.decode(base64Data, Base64.DEFAULT)
                pendingSaveBytes = bytes
                runOnUiThread {
                    createFileLauncher.launch(filename)
                }
            } catch (e: Exception) {
                runOnUiThread {
                    Toast.makeText(this@MainActivity, "Lỗi xuất tệp: ${e.message}", Toast.LENGTH_LONG).show()
                }
            }
        }

        @JavascriptInterface
        fun shareFileBase64(filename: String, mimeType: String, base64Data: String) {
            Thread {
                try {
                    val bytes = Base64.decode(base64Data, Base64.DEFAULT)
                    val shareDir = File(cacheDir, "shared_cad")
                    shareDir.mkdirs()
                    // Clean up previous temporary share files so cache doesn't grow indefinitely
                    shareDir.listFiles()?.forEach { old ->
                        if (System.currentTimeMillis() - old.lastModified() > 3600_000L) old.delete()
                    }
                    val outFile = File(shareDir, filename)
                    FileOutputStream(outFile).use { it.write(bytes) }
                    val contentUri = FileProvider.getUriForFile(
                        this@MainActivity,
                        "$packageName.fileprovider",
                        outFile
                    )
                    val sendIntent = Intent(Intent.ACTION_SEND).apply {
                        type = mimeType
                        putExtra(Intent.EXTRA_STREAM, contentUri)
                        addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                    }
                    runOnUiThread {
                        startActivity(Intent.createChooser(sendIntent, "Chia sẻ bản vẽ"))
                    }
                } catch (e: Exception) {
                    runOnUiThread {
                        Toast.makeText(this@MainActivity, "Lỗi chia sẻ: ${e.message}", Toast.LENGTH_LONG).show()
                    }
                }
            }.start()
        }

        @JavascriptInterface
        fun showToast(msg: String) {
            runOnUiThread {
                Toast.makeText(this@MainActivity, msg, Toast.LENGTH_SHORT).show()
            }
        }

        @JavascriptInterface
        fun exitApp() {
            runOnUiThread { finish() }
        }
    }
}
