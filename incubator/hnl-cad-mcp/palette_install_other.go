//go:build !windows

package main

import (
	"errors"
	"io"
)

func compilePalettes(string, io.Writer) (map[string][]byte, error) {
	return nil, errors.New("Windows only")
}
