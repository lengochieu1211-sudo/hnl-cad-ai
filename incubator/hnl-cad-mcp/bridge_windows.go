package main

import (
	"bytes"
	"context"
	"encoding/base64"
	"encoding/binary"
	"encoding/json"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"syscall"
	"time"
	"unicode/utf16"
	"unsafe"
)

func consoleUTF8() {
	k := syscall.NewLazyDLL("kernel32.dll")
	k.NewProc("SetConsoleOutputCP").Call(65001)
	k.NewProc("SetConsoleCP").Call(65001)
}
func callWindows(name string, a M) (any, error) {
	// Serialize local CAD calls across all MCP clients.
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()
	k := syscall.NewLazyDLL("kernel32.dll")
	mutexName, _ := syscall.UTF16PtrFromString(`Local\HNL.CAD.MCP.Pro.CADAccess`)
	h, _, e := k.NewProc("CreateMutexW").Call(0, 0, uintptr(unsafe.Pointer(mutexName)))
	if h == 0 {
		return nil, fmt.Errorf("Cannot create CAD mutex: %v", e)
	}
	defer k.NewProc("CloseHandle").Call(h)
	wait, _, _ := k.NewProc("WaitForSingleObject").Call(h, 10000)
	if wait != 0 && wait != 0x80 {
		return nil, fmt.Errorf("Another HNL CAD operation is busy; try again after it finishes")
	}
	defer k.NewProc("ReleaseMutex").Call(h)
	b, _ := json.Marshal(M{"name": name, "arguments": a})
	u := utf16.Encode([]rune(string(bridge)))
	raw := make([]byte, len(u)*2)
	for i, v := range u {
		binary.LittleEndian.PutUint16(raw[i*2:], v)
	}
	ctx, cancel := context.WithTimeout(context.Background(), 90*time.Second)
	defer cancel()
	root := os.Getenv("SystemRoot")
	if root == "" {
		root = `C:\Windows`
	}
	ps := filepath.Join(root, "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
	cmd := exec.CommandContext(ctx, ps, "-NoLogo", "-NoProfile", "-NonInteractive", "-STA", "-EncodedCommand", base64.StdEncoding.EncodeToString(raw))
	cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true, CreationFlags: 0x08000000}
	cmd.Stdin = bytes.NewReader(b)
	var errbuf bytes.Buffer
	cmd.Stderr = &errbuf
	out, err := cmd.Output()
	if ctx.Err() != nil {
		return nil, fmt.Errorf("CAD timeout: inspect DWG before retrying; operation may have partially completed")
	}
	if err != nil {
		return nil, fmt.Errorf("CAD bridge failed: %v: %s", err, errbuf.String())
	}
	var r struct {
		OK     bool   `json:"ok"`
		Result any    `json:"result"`
		Error  string `json:"error"`
	}
	if err = json.Unmarshal(bytes.TrimPrefix(out, []byte{0xef, 0xbb, 0xbf}), &r); err != nil {
		return nil, fmt.Errorf("Invalid CAD response: %v; inspect DWG before retrying", err)
	}
	if !r.OK {
		return nil, fmt.Errorf("%s", r.Error)
	}
	return r.Result, nil
}

// Do not replace a running CAD or installed MCP process.
func checkInstallProcesses() error {
	h, e := syscall.CreateToolhelp32Snapshot(syscall.TH32CS_SNAPPROCESS, 0)
	if e != nil {
		return fmt.Errorf("Cannot inspect running processes: %w", e)
	}
	defer syscall.CloseHandle(h)
	var pe syscall.ProcessEntry32
	pe.Size = uint32(unsafe.Sizeof(pe))
	e = syscall.Process32First(h, &pe)
	for e == nil {
		name := strings.ToLower(syscall.UTF16ToString(pe.ExeFile[:]))
		if pe.ProcessID != uint32(os.Getpid()) && (name == "acad.exe" || name == "acadlt.exe" || name == "hnl-cad-mcp.exe") {
			return fmt.Errorf("Close %s before installing / repairing HNL CAD MCP", name)
		}
		e = syscall.Process32Next(h, &pe)
	}
	if e != syscall.ERROR_NO_MORE_FILES {
		return fmt.Errorf("Cannot inspect running processes: %w", e)
	}
	return nil
}
