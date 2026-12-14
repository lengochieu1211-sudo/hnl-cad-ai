//go:build !windows

package main

import "errors"

func consoleUTF8()                       {}
func callWindows(string, M) (any, error) { return nil, errors.New("Windows only") }

func checkInstallProcesses() error { return errors.New("Windows only") }
