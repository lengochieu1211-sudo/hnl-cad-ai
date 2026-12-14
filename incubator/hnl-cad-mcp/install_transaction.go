package main

import (
	"errors"
	"fmt"
	"io"
	"os"
)

type coreFile struct {
	path string
	data []byte
}
type coreSnapshot struct {
	coreFile
	old     []byte
	existed bool
}

// Preflight all targets; restore exact previous bytes on handled write failures.
// This is not crash/power-loss recovery. Existing backups are retained.
func applyCoreFiles(files []coreFile, log io.Writer, write func(string, []byte) error) error {
	snapshots := make([]coreSnapshot, 0, len(files))
	for _, f := range files {
		old, err := os.ReadFile(f.path)
		if err != nil && !os.IsNotExist(err) {
			return fmt.Errorf("Preflight %s: %w", f.path, err)
		}
		snapshots = append(snapshots, coreSnapshot{f, old, err == nil})
	}
	for i, s := range snapshots {
		err := write(s.path, s.data)
		if err == nil {
			err = verifyBytes(s.path, s.data)
		}
		if err == nil {
			fmt.Fprintln(log, "Core file verified:", s.path)
			continue
		}
		failure := fmt.Errorf("Cài đặt lỗi tại %s: %w", s.path, err)
		// Include the failing target: a write can fail after altering its bytes.
		for j := i; j >= 0; j-- {
			prev := snapshots[j]
			var restore error
			if prev.existed {
				if verifyBytes(prev.path, prev.old) != nil {
					restore = put(prev.path, prev.old)
					if restore == nil {
						restore = verifyBytes(prev.path, prev.old)
					}
				}
			} else {
				restore = os.Remove(prev.path)
				if os.IsNotExist(restore) {
					restore = nil
				}
			}
			if restore != nil {
				failure = errors.Join(failure, fmt.Errorf("Khôi phục thất bại %s: %w", prev.path, restore))
			}
		}
		fmt.Fprintln(log, "Đã thử khôi phục các file bị ảnh hưởng. Kiểm tra lỗi khôi phục nếu có.")
		return failure
	}
	return nil
}
