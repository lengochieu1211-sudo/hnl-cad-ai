package main

import (
	"bytes"
	"errors"
	"os"
	"path/filepath"
	"testing"
)

func TestCoreInstallRestoreOnWriteFailure(t *testing.T) {
	dir := t.TempDir()
	old := filepath.Join(dir, "worker")
	fresh := filepath.Join(dir, "dll")
	manifest := filepath.Join(dir, "manifest")
	if e := put(old, []byte("old worker")); e != nil {
		t.Fatal(e)
	}
	if e := put(manifest, []byte("old manifest")); e != nil {
		t.Fatal(e)
	}
	files := []coreFile{{old, []byte("new worker")}, {fresh, []byte("new dll")}, {manifest, []byte("new manifest")}}
	err := applyCoreFiles(files, &bytes.Buffer{}, func(path string, b []byte) error {
		if e := backed(path, b); e != nil {
			return e
		}
		if path == manifest {
			return errors.New("simulated failure after write")
		}
		return nil
	})
	if err == nil {
		t.Fatal("unexpected success")
	}
	if e := verifyBytes(old, []byte("old worker")); e != nil {
		t.Fatal(e)
	}
	if e := verifyBytes(manifest, []byte("old manifest")); e != nil {
		t.Fatal(e)
	}
	if _, e := os.Stat(fresh); !os.IsNotExist(e) {
		t.Fatal("new file left behind", e)
	}
}
func TestCoreInstallPreflightDoesNotMutate(t *testing.T) {
	dir := t.TempDir()
	old := filepath.Join(dir, "worker")
	if e := put(old, []byte("old")); e != nil {
		t.Fatal(e)
	}
	calls := 0
	err := applyCoreFiles([]coreFile{{old, []byte("new")}, {dir, []byte("invalid")}}, &bytes.Buffer{}, func(p string, b []byte) error { calls++; return backed(p, b) })
	if err == nil || calls != 0 {
		t.Fatal(err, calls)
	}
	if e := verifyBytes(old, []byte("old")); e != nil {
		t.Fatal(e)
	}
}
