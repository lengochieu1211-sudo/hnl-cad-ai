//go:build !windows

package main

import "errors"

func consoleUTF8()                       {}
func callWindows(string, M) (any, error) { return nil, errors.New("Windows only") }

func checkInstallProcesses() error { return errors.New("Windows only") }

// The optional Windows browser launcher is unavailable on other platforms.
func openLocalBrowser(string) error { return errors.New("Windows only") }
