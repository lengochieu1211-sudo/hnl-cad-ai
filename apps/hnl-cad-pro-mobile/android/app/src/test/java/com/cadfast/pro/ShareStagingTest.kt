package com.cadfast.pro

import java.io.File
import org.junit.Assert.*
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class ShareStagingTest {
    @get:Rule val temp = TemporaryFolder()

    @Test fun sameNameNeverOverwritesEarlierShare() {
        val cache = temp.newFolder()
        val first = stageShareFile(cache, "Bản vẽ.dwg", byteArrayOf(1, 2))
        val second = stageShareFile(cache, "Bản vẽ.dwg", byteArrayOf(3, 4))
        assertNotEquals(first.parentFile, second.parentFile)
        assertEquals("Bản vẽ.dwg", first.name)
        assertArrayEquals(byteArrayOf(1, 2), first.readBytes())
        assertArrayEquals(byteArrayOf(3, 4), second.readBytes())
    }

    @Test fun leafFilenameRemainsInsideSession() {
        val cache = temp.newFolder()
        val first = stageShareFile(cache, "../../bản vẽ.dxf", byteArrayOf(9))
        val second = stageShareFile(cache, "C:\\notes\\bảng.xlsx", byteArrayOf(8))
        assertEquals("bản vẽ.dxf", first.name)
        assertEquals("bảng.xlsx", second.name)
        assertEquals(File(cache, "shared_cad").canonicalFile, first.parentFile!!.parentFile!!.canonicalFile)
        assertFalse(File(cache, "bản vẽ.dxf").exists())
    }

    @Test fun rejectsInvalidLeavesWithoutCreatingFiles() {
        val cache = temp.newFolder()
        for (invalid in listOf("", " ", ".", "..", "folder/", "bad\u0000.dwg", "x".repeat(241))) {
            try {
                stageShareFile(cache, invalid, byteArrayOf(1))
                fail("Invalid filename should fail")
            } catch (_: IllegalArgumentException) { }
        }
        assertFalse(File(cache, "shared_cad").exists())
    }

    @Test fun expiresOnlyOldShares() {
        val cache = temp.newFolder()
        val root = File(cache, "shared_cad").apply { mkdir() }
        val oldFlat = File(root, "legacy.dwg").apply { writeText("old") }
        val oldDir = File(root, "old-session").apply { mkdir() }
        File(oldDir, "drawing.dwg").writeText("old")
        val fresh = File(root, "fresh.dwg").apply { writeText("active") }
        val cutoff = System.currentTimeMillis() - 7200_000L
        assertTrue(oldFlat.setLastModified(cutoff))
        assertTrue(oldDir.setLastModified(cutoff))
        val result = stageShareFile(cache, "new.dwg", byteArrayOf(7))
        assertFalse(oldFlat.exists())
        assertFalse(oldDir.exists())
        assertTrue(fresh.exists())
        assertArrayEquals(byteArrayOf(7), result.readBytes())
    }
}
