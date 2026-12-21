package com.cadfast.pro

import java.io.File
import java.util.UUID

/** Stage only a leaf filename under a unique private cache directory. */
internal fun stageShareFile(cacheDir: File, filename: String, bytes: ByteArray): File {
    val leaf = filename.substringAfterLast('/').substringAfterLast('\\').trim()
    require(leaf.isNotBlank() && leaf != "." && leaf != ".." &&
        leaf.toByteArray(Charsets.UTF_8).size <= 240 &&
        leaf.none { it.isISOControl() }) { "Tên tệp chia sẻ không hợp lệ." }

    val root = File(cacheDir, "shared_cad")
    require(root.isDirectory || root.mkdirs() || root.isDirectory) { "Không tạo được thư mục chia sẻ." }
    val now = System.currentTimeMillis()
    // Keep the existing one-hour TTL. Clean up old flat files and old share directories.
    root.listFiles()?.forEach { old ->
        if (now - old.lastModified() > 3600_000L) old.deleteRecursively()
    }
    val session = File(root, UUID.randomUUID().toString())
    require(session.mkdir()) { "Không tạo được phiên chia sẻ." }
    val output = File(session, leaf)
    try {
        output.writeBytes(bytes)
        return output
    } catch (error: Exception) {
        session.deleteRecursively()
        throw error
    }
}
