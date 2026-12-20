package main

import (
	"bytes"
	"errors"
	"os"
	"path/filepath"
	"time"
)

// Compare the exact snapshot that was parsed, not a second unvalidated file.
// Missing-to-present, content changes, and replaced file identities fail closed.
// This check does not provide an atomic compare-and-swap with the final rename.
func confirmClientConfigSnapshot(path string, before clientConfigSnapshot) error {
	now, err := readClientConfigSnapshot(path)
	if before.info == nil {
		if os.IsNotExist(err) {
			return nil
		}
		return errClientConfigChanged
	}
	if err != nil || !sameClientConfigInfo(before.info, now.info) || !bytes.Equal(before.raw, now.raw) {
		return errClientConfigChanged
	}
	return nil
}

// Backups stay beside their originating config; never log their contents or
// include them in HNL project backups. CreateTemp uses restrictive file mode
// on systems that honor Unix permissions; Windows inherits directory ACLs.
func saveClientConfigBackup(path string, raw []byte) error {
	f, err := os.CreateTemp(filepath.Dir(path), filepath.Base(path)+".hnl-backup-"+time.Now().Format("20060102-150405.000000000")+"-")
	if err != nil {
		return err
	}
	name := f.Name()
	complete := false
	defer func() {
		if !complete {
			_ = os.Remove(name)
		}
	}()
	if _, err = f.Write(raw); err == nil {
		err = f.Sync()
	}
	if closeErr := f.Close(); err == nil {
		err = closeErr
	}
	if err != nil {
		return err
	}
	snapshot, err := readClientConfigSnapshot(name)
	if err != nil || !bytes.Equal(snapshot.raw, raw) {
		return errors.New("Client config backup verification failed")
	}
	complete = true
	return nil
}

func writeClientConfigSnapshot(path string, before clientConfigSnapshot, next []byte) error {
	if len(next) > clientConfigLimit {
		return errClientConfigSize
	}
	if err := confirmClientConfigSnapshot(path, before); err != nil {
		return err
	}
	if before.info != nil {
		if bytes.Equal(before.raw, next) {
			return nil
		}
		if err := saveClientConfigBackup(path, before.raw); err != nil {
			return err
		}
		// Preserve the verified backup even if a subsequent check fails.
		if err := confirmClientConfigSnapshot(path, before); err != nil {
			return err
		}
	}
	if err := put(path, next); err != nil {
		return err
	}
	after, err := readClientConfigSnapshot(path)
	if err != nil || !bytes.Equal(after.raw, next) {
		return errors.New("Client config write verification failed; check local backup")
	}
	return nil
}
