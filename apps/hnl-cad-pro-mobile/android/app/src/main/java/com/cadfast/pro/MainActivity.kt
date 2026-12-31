package com.cadfast.pro

import android.annotation.SuppressLint
import android.content.ClipData
import android.content.ClipboardManager
import android.content.ClipDescription
import android.content.Intent
import android.graphics.Color
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.PersistableBundle
import android.provider.OpenableColumns
import android.provider.DocumentsContract
import android.util.Base64
import android.webkit.ConsoleMessage
import android.webkit.JavascriptInterface
import android.webkit.MimeTypeMap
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
import androidx.annotation.RequiresApi
import androidx.core.content.FileProvider
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.webkit.WebViewAssetLoader
import org.json.JSONObject
import org.json.JSONArray
import java.util.UUID
import java.util.Locale
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicLong
import java.util.concurrent.atomic.AtomicReference
import java.io.ByteArrayInputStream

class MainActivity : AppCompatActivity() {

    private lateinit var rootContainer: FrameLayout
    private lateinit var webView: WebView
    private data class IncomingRequest(val sequence: Long, val uri: Uri)
    private val deliverySequence = AtomicLong()
    private val pendingIncoming = AtomicReference<IncomingRequest?>(null)
    private fun acceptedIncoming(uri: Uri): IncomingRequest {
        val request = IncomingRequest(deliverySequence.incrementAndGet(), uri)
        streamedUris.clear()
        return request
    }
    @Volatile private var webReady = false
    private val assetUrl = "https://appassets.androidplatform.net/assets/web/index.html"
    private var pendingSaveBytes: ByteArray? = null
    private var lastBackExitTap: Long = 0L
    private data class FolderEntry(val parts: List<String>, val data: ByteArray?)
    private data class PendingArchiveFolder(val name: String, val entries: List<FolderEntry>)
    private var pendingArchiveFolder: PendingArchiveFolder? = null
    private var writingArchiveFolder = false
    private val maxFolderBytes = 24 * 1024 * 1024
    private val folderPicker = registerForActivityResult(ActivityResultContracts.OpenDocumentTree()) { tree ->
        val archive = pendingArchiveFolder
        pendingArchiveFolder = null
        when {
            tree == null -> archiveStatus("cancelled", "Đã hủy chọn thư mục.")
            archive == null -> archiveStatus("error", "Vui lòng chọn lại gói nén.")
            else -> {
                writingArchiveFolder = true
                Thread { writeArchiveFolder(tree, archive) }.start()
            }
        }
    }

    private fun archiveStatus(state: String, message: String) {
        Toast.makeText(this, message, Toast.LENGTH_LONG).show()
        if (::webView.isInitialized && webReady && !isDestroyed) {
            val detail = JSONObject().put("state", state).put("message", message)
            webView.evaluateJavascript("window.dispatchEvent(new CustomEvent('hnl-archive-folder-status',{detail:$detail}));", null)
        }
    }

    private fun parseArchiveFolder(archiveName: String, payload: String): PendingArchiveFolder {
        require(payload.length <= (maxFolderBytes * 4 / 3) + 350_000) { "Gói vượt giới hạn 24 MiB." }
        val items = JSONArray(payload)
        require(items.length() in 1..150) { "Chỉ hỗ trợ tối đa 150 mục mỗi lần." }
        var total = 0L
        val explicit = mutableSetOf<String>()
        val allPaths = mutableSetOf<String>()
        val files = mutableSetOf<String>()
        val parentNames = mutableMapOf<String, String>()
        val invalid = charArrayOf(':', '*', '?', '"', '<', '>', '|', '\\')
        val entries = (0 until items.length()).map { i ->
            val item = items.getJSONObject(i)
            val path = item.getString("path")
            require(path.length in 1..650) { "Đường dẫn trong gói nén không hợp lệ." }
            val parts = path.split("/")
            require(parts.size <= 24 && parts.all { p ->
                p.length in 1..128 && p != "." && p != ".." && p == p.trim() &&
                    p.none { c -> c.isISOControl() || c in invalid }
            }) { "Tên tệp hoặc thư mục trong gói nén không hợp lệ." }
            val folded = parts.map { it.lowercase(Locale.ROOT) }
            for (end in 1..folded.size) {
                val key = folded.take(end).joinToString("/")
                val spelling = parts.take(end).joinToString("/")
                val previous = parentNames.putIfAbsent(key, spelling)
                require(previous == null || previous == spelling) { "Gói nén có đường dẫn trùng tên." }
                allPaths.add(key)
            }
            val relative = folded.joinToString("/")
            require(explicit.add(relative)) { "Gói nén có tên tệp trùng nhau." }
            val dir = item.getBoolean("directory")
            val data = if (dir) null else {
                files.add(relative)
                val encoded = item.getString("base64")
                val body = encoded.trimEnd('=')
                require(encoded.length % 4 == 0 && encoded.length - body.length <= 2 &&
                    body.all { c -> c in 'A'..'Z' || c in 'a'..'z' || c in '0'..'9' || c == '+' || c == '/' }) {
                    "Dữ liệu tệp trong gói nén không hợp lệ."
                }
                val length = encoded.length / 4L * 3L - (encoded.length - body.length)
                total += length
                require(total <= maxFolderBytes) { "Gói vượt giới hạn 24 MiB." }
                Base64.decode(encoded, Base64.NO_WRAP).also { require(it.size.toLong() == length) }
            }
            FolderEntry(parts, data)
        }
        require(allPaths.size <= 250) { "Gói nén có quá nhiều thư mục lồng nhau." }
        for (path in allPaths) {
            var slash = path.indexOf('/')
            while (slash >= 0) {
                require(path.substring(0, slash) !in files) { "Tên tệp trùng đường dẫn thư mục trong gói nén." }
                slash = path.indexOf('/', slash + 1)
            }
        }
        val name = archiveName.substringAfterLast('/').substringAfterLast('\\')
            .replace(Regex("(?i)\\.(tar\\.(gz|bz2|xz)|zip|rar|7z|tar|gz|tgz|bz2|xz|cab|iso|jar|epub)$"), "")
            .map { if (it.isISOControl() || it in invalid || it == '/') '_' else it }.joinToString("")
            .trim().trim('.').take(80).ifEmpty { "Giai nen" }
        return PendingArchiveFolder(name, entries)
    }

    private fun writeArchiveFolder(tree: Uri, archive: PendingArchiveFolder) {
        var createdRoot: Uri? = null
        try {
            val selected = DocumentsContract.buildDocumentUriUsingTree(tree, DocumentsContract.getTreeDocumentId(tree))
            val childUri = DocumentsContract.buildChildDocumentsUriUsingTree(tree, DocumentsContract.getDocumentId(selected))
            val existing = mutableSetOf<String>()
            requireNotNull(contentResolver.query(childUri, arrayOf(DocumentsContract.Document.COLUMN_DISPLAY_NAME), null, null, null)) {
                "Không đọc được thư mục đích."
            }.use { cursor ->
                while (cursor.moveToNext()) cursor.getString(0)?.let { existing.add(it.lowercase(Locale.ROOT)) }
            }
            var name = archive.name
            var counter = 2
            while (name.lowercase(Locale.ROOT) in existing && counter <= 1000) name = "${archive.name} (${counter++})"
            require(name.lowercase(Locale.ROOT) !in existing)
            fun create(parent: Uri, type: String, filename: String): Uri =
                requireNotNull(DocumentsContract.createDocument(contentResolver, parent, type, filename))
            val root = create(selected, DocumentsContract.Document.MIME_TYPE_DIR, name)
            createdRoot = root
            val dirs = mutableMapOf("" to root)
            fun directory(parts: List<String>): Uri {
                var prefix = ""
                var parent = root
                for (part in parts) {
                    prefix = if (prefix.isEmpty()) part else "$prefix/$part"
                    parent = dirs[prefix] ?: create(parent, DocumentsContract.Document.MIME_TYPE_DIR, part).also { dirs[prefix] = it }
                }
                return parent
            }
            var count = 0
            for (entry in archive.entries) {
                val data = entry.data
                if (data == null) {
                    directory(entry.parts)
                } else {
                    val filename = entry.parts.last()
                    val extension = filename.substringAfterLast('.', "").lowercase(Locale.ROOT)
                    val mime = MimeTypeMap.getSingleton().getMimeTypeFromExtension(extension) ?: "application/octet-stream"
                    val output = create(directory(entry.parts.dropLast(1)), mime, filename)
                    requireNotNull(contentResolver.openOutputStream(output)).use { it.write(data); it.flush() }
                    count++
                }
            }
            runOnUiThread {
                writingArchiveFolder = false
                archiveStatus("success", "Đã giải nén $count tệp vào thư mục «$name».")
            }
        } catch (_: Exception) {
            runOnUiThread {
                writingArchiveFolder = false
                archiveStatus("error", if (createdRoot == null) "Không tạo được thư mục giải nén." else "Giải nén chưa hoàn tất. Thư mục mới có thể chỉ chứa một phần tệp.")
            }
        }
    }

    // Zero-copy binary file streaming registry (token -> ContentResolver Uri)
    private val streamedUris = ConcurrentHashMap<String, Uri>()

    private val openFileLauncher =
        registerForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
            if (uri != null) {
                val request = acceptedIncoming(uri)
                if (webReady) deliverUriToWeb(request) else pendingIncoming.set(request)
            }
        }

    private val createFileLauncher =
        registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
            val uri = if (result.resultCode == android.app.Activity.RESULT_OK) result.data?.data else null
            val bytes = pendingSaveBytes
            pendingSaveBytes = null
            if (uri != null && bytes != null) {
                Thread {
                    try {
                        requireNotNull(contentResolver.openOutputStream(uri)) { "Không mở được tệp đích" }.use { out ->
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
        if (savedInstanceState == null) handleIntent(intent)
        else savedInstanceState.getString("pending-open-uri")?.let(Uri::parse)?.let {
            if (LocalWebPolicy.allowIncomingContent(it.toString())) pendingIncoming.set(acceptedIncoming(it))
        }
        webView.loadUrl(assetUrl)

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
        webReady = false
        streamedUris.clear()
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
            allowContentAccess = false
            useWideViewPort = true
            loadWithOverviewMode = true
            setSupportZoom(false)
            builtInZoomControls = false
            displayZoomControls = false
            mixedContentMode = WebSettings.MIXED_CONTENT_NEVER_ALLOW
            mediaPlaybackRequiresUserGesture = false
        }

        webView.webViewClient = object : WebViewClient() {
            override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
                return request.method != "GET" ||
                    !LocalWebPolicy.allowNavigation(request.url.toString(), request.isForMainFrame)
            }

            private fun denied(status: Int, reason: String) = WebResourceResponse(
                "text/plain", "UTF-8", status, reason,
                mapOf("Cache-Control" to "no-store", "X-Content-Type-Options" to "nosniff"),
                ByteArrayInputStream(ByteArray(0))
            )

            override fun shouldInterceptRequest(
                view: WebView,
                request: WebResourceRequest
            ): WebResourceResponse? {
                if (request.method != "GET") return denied(403, "Forbidden")
                val url = request.url
                if (!request.isForMainFrame && LocalWebPolicy.isInlineResource(url.toString())) return null
                val token = LocalWebPolicy.nativeFileToken(url.toString())
                if (token != null) {
                    // Native file capabilities are one-time reads, never pages or cross-origin resources.
                    if (request.isForMainFrame) return denied(403, "Forbidden")
                    val targetUri = streamedUris.remove(token) ?: return denied(404, "Not Found")
                    try {
                        val inputStream = contentResolver.openInputStream(targetUri)
                        if (inputStream != null) return WebResourceResponse(
                            "application/octet-stream", null, 200, "OK",
                            mapOf("Cache-Control" to "no-store", "X-Content-Type-Options" to "nosniff"),
                            inputStream
                        )
                    } catch (_: Exception) { }
                    return denied(404, "Not Found")
                }
                if (LocalWebPolicy.isBundledAsset(url.toString())) {
                    if (request.isForMainFrame && !LocalWebPolicy.allowNavigation(url.toString(), true)) {
                        return denied(403, "Forbidden")
                    }
                    return assetLoader.shouldInterceptRequest(url) ?: denied(404, "Not Found")
                }
                return denied(403, "Forbidden")
            }

            @RequiresApi(Build.VERSION_CODES.O)
            override fun onRenderProcessGone(
                view: WebView,
                detail: RenderProcessGoneDetail
            ): Boolean {
                if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return false
                val crashed = detail.didCrash()
                rootContainer.removeView(view)
                view.destroy()
                if (view === webView && !isFinishing && !isDestroyed) {
                    setupWebView()
                    // A crashed document can crash the next renderer again. Avoid an automatic loop.
                    webView.loadUrl(if (crashed) "$assetUrl?viewer-recovery=crash" else assetUrl)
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
        setIntent(intent)
        handleIntent(intent)
        if (webReady) takePendingIncoming()?.let(::deliverUriToWeb)
    }

    override fun onResume() {
        super.onResume()
        if (::webView.isInitialized && webReady) {
            webView.evaluateJavascript("window.dispatchEvent(new Event('hnl-native-foreground'));", null)
        }
    }

    override fun onPause() {
        if (::webView.isInitialized && webReady) {
            webView.evaluateJavascript("window.dispatchEvent(new Event('hnl-native-background'));", null)
        }
        // Intentionally do not reload or recreate the WebView when switching apps.
        super.onPause()
    }

    override fun onSaveInstanceState(outState: Bundle) {
        pendingIncoming.get()?.let { outState.putString("pending-open-uri", it.uri.toString()) }
        super.onSaveInstanceState(outState)
    }

    private fun takePendingIncoming(): IncomingRequest? = pendingIncoming.getAndSet(null)

    private fun handleIntent(intent: Intent?) {
        if (intent == null) return
        val uri: Uri? = try {
            when (intent.action) {
                Intent.ACTION_VIEW -> intent.data ?: intent.clipData?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.uri
                Intent.ACTION_SEND -> {
                    val stream: Uri? = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                        intent.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java)
                    } else {
                        @Suppress("DEPRECATION")
                        intent.getParcelableExtra(Intent.EXTRA_STREAM)
                    }
                    stream ?: intent.clipData?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.uri
                }
                else -> null
            }
        } catch (_: RuntimeException) { null }
        if (uri != null) {
            if (LocalWebPolicy.allowIncomingContent(uri.toString())) pendingIncoming.set(acceptedIncoming(uri))
            else Toast.makeText(this, "Hãy chọn tệp qua bộ chọn tài liệu Android.", Toast.LENGTH_SHORT).show()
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

    private fun deliverUriToWeb(request: IncomingRequest) {
        val targetView = webView
        if (!LocalWebPolicy.allowIncomingContent(request.uri.toString())) return
        Thread {
            try {
                val fileName = resolveDisplayName(request.uri)
                val token = UUID.randomUUID().toString()
                val fileUrl = "https://appassets.androidplatform.net/native-file/$token"
                val escapedName = JSONObject.quote(fileName)
                val escapedUrl = JSONObject.quote(fileUrl)
                val js = "window.__onAndroidFileUrl && window.__onAndroidFileUrl($escapedName, $escapedUrl);"
                runOnUiThread {
                    if (request.sequence != deliverySequence.get() || isFinishing || isDestroyed) return@runOnUiThread
                    if (targetView !== webView || !webReady) {
                        // A renderer replacement during provider I/O must not lose a still-pending new file.
                        if (webReady) deliverUriToWeb(request) else pendingIncoming.set(request)
                        return@runOnUiThread
                    }
                    streamedUris.clear()
                    streamedUris[token] = request.uri
                    targetView.evaluateJavascript(js, null)
                }
            } catch (_: Exception) {
                runOnUiThread {
                    if (request.sequence == deliverySequence.get() && targetView === webView)
                        Toast.makeText(this, "Không thể mở tệp đã chọn.", Toast.LENGTH_LONG).show()
                }
            }
        }.start()
    }

    inner class NativeBridge {
        @JavascriptInterface
        fun extractArchiveFolder(archiveName: String, payloadJson: String) {
            val archive = try {
                parseArchiveFolder(archiveName, payloadJson)
            } catch (e: Exception) {
                runOnUiThread { archiveStatus("error", e.message ?: "Gói nén không hợp lệ.") }
                return
            }
            runOnUiThread {
                if (pendingArchiveFolder != null || writingArchiveFolder) {
                    archiveStatus("error", "Đang xử lý một lượt giải nén khác.")
                    return@runOnUiThread
                }
                pendingArchiveFolder = archive
                try {
                    folderPicker.launch(null)
                } catch (_: Exception) {
                    pendingArchiveFolder = null
                    archiveStatus("error", "Không mở được trình chọn thư mục.")
                }
            }
        }

        // Write only the text explicitly selected in our local PDF viewer; never read clipboard content.
        @JavascriptInterface
        fun copyPdfText(text: String): Boolean {
            if (text.isBlank() || text.length > 200_000) return false
            return try {
                val clipboard = getSystemService(ClipboardManager::class.java) ?: return false
                val clip = ClipData.newPlainText("PDF", text)
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    clip.description.extras = PersistableBundle().apply {
                        putBoolean(ClipDescription.EXTRA_IS_SENSITIVE, true)
                    }
                }
                clipboard.setPrimaryClip(clip)
                true
            } catch (_: RuntimeException) {
                false
            }
        }

        @JavascriptInterface
        @Suppress("DEPRECATION")
        fun getAppVersionName(): String =
            packageManager.getPackageInfo(packageName, 0).versionName.orEmpty()

        @JavascriptInterface
        fun openFilePicker() {
            runOnUiThread {
                openFileLauncher.launch(arrayOf("*/*"))
            }
        }

        @JavascriptInterface
        fun checkPendingIntentFile(): Boolean {
            webReady = true
            val uri = takePendingIncoming() ?: return false
            deliverUriToWeb(uri)
            return true
        }

        @JavascriptInterface
        fun saveFileBase64(filename: String, mimeType: String, base64Data: String) {
            try {
                val bytes = Base64.decode(base64Data, Base64.DEFAULT)
                runOnUiThread {
                    if (pendingSaveBytes != null) {
                        Toast.makeText(this@MainActivity, "Hãy hoàn tất lượt lưu đang mở.", Toast.LENGTH_SHORT).show()
                        return@runOnUiThread
                    }
                    val fileType = when (mimeType) {
                        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "image/png", "image/jpeg", "image/webp", "image/gif", "image/bmp", "application/zip" -> mimeType
                        else -> "*/*"
                    }
                    val request = Intent(Intent.ACTION_CREATE_DOCUMENT)
                        .addCategory(Intent.CATEGORY_OPENABLE)
                        .setType(fileType)
                        .putExtra(Intent.EXTRA_TITLE, filename.substringAfterLast('/').substringAfterLast('\\'))
                    pendingSaveBytes = bytes
                    try {
                        createFileLauncher.launch(request)
                    } catch (e: Exception) {
                        pendingSaveBytes = null
                        Toast.makeText(this@MainActivity, "Không mở được nơi lưu tệp.", Toast.LENGTH_LONG).show()
                    }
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
                    // Each share owns an independent temporary file; never overwrite a previous share.
                    val outFile = stageShareFile(cacheDir, filename, bytes)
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
