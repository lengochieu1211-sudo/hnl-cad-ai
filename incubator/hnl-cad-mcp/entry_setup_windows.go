//go:build windows && setup

package main

import (
	"bytes"
	_ "embed"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"syscall"
	"time"
	"unsafe"
)

//go:embed payload.exe
var setupPayload []byte

var user32 = syscall.NewLazyDLL("user32.dll")
var kernel32 = syscall.NewLazyDLL("kernel32.dll")
var gdi32 = syscall.NewLazyDLL("gdi32.dll")
var hwnd, labelLog, status, installButton, openButton, font, headerFont, progress uintptr
var checks [3]uintptr
var instance uintptr
var busy bool
var logPath string
var results = make(chan setupResult, 1)
var windowClass = wide("HNL.CAD.MCP.Setup.040")

const doneMessage = 0x8001

type setupResult struct {
	code    int
	message string
}
type wndClass struct {
	style                              uint32
	proc                               uintptr
	clsExtra, wndExtra                 int32
	instance, icon, cursor, background uintptr
	menu, name                         *uint16
}
type msg struct {
	hwnd           uintptr
	message        uint32
	wparam, lparam uintptr
	time           uint32
	x, y           int32
	private        uint32
}

func wide(s string) *uint16                  { p, _ := syscall.UTF16PtrFromString(s); return p }
func u(name string, args ...uintptr) uintptr { r, _, _ := user32.NewProc(name).Call(args...); return r }
func text(h uintptr, s string)               { u("SetWindowTextW", h, uintptr(unsafe.Pointer(wide(s)))) }
func message(s string, flags uintptr) {
	u("MessageBoxW", hwnd, uintptr(unsafe.Pointer(wide(s))), uintptr(unsafe.Pointer(wide("HNL CAD MCP Pro"))), flags)
}
func enable(h uintptr, b bool) {
	var x uintptr
	if b {
		x = 1
	}
	u("EnableWindow", h, x)
}
func ctrl(class, title string, style, ex uintptr, x, y, w, h, id int) uintptr {
	c := u("CreateWindowExW", ex, uintptr(unsafe.Pointer(wide(class))), uintptr(unsafe.Pointer(wide(title))), 0x50000000|style, uintptr(x), uintptr(y), uintptr(w), uintptr(h), hwnd, uintptr(id), instance, 0)
	if c == 0 {
		panic("Không thể tạo control: " + class)
	}
	u("SendMessageW", c, 0x30, font, 1)
	return c
}
func cadVersions() string {
	versions := []string{"R19.0", "R19.1", "R20.0", "R20.1", "R21.0", "R22.0", "R23.0", "R23.1", "R24.0", "R24.1", "R24.2", "R24.3", "R25.0", "R25.1", "R26.0"}
	var found []string
	for i, v := range versions {
		for _, root := range []syscall.Handle{syscall.HKEY_LOCAL_MACHINE, syscall.HKEY_CURRENT_USER} {
			var key syscall.Handle
			if syscall.RegOpenKeyEx(root, wide(`SOFTWARE\Autodesk\AutoCAD\`+v), 0, syscall.KEY_READ|0x100, &key) == nil {
				syscall.RegCloseKey(key)
				found = append(found, fmt.Sprintf("AutoCAD %d (%s)", 2013+i, v))
				break
			}
		}
	}
	if len(found) == 0 {
		return "Chưa phát hiện AutoCAD trong Registry. Có thể cài bundle theo tài khoản Windows."
	}
	return strings.Join(found, "  |  ")
}
func makeFont(height, weight int) uintptr {
	r, _, _ := gdi32.NewProc("CreateFontW").Call(uintptr(int64(-height)), 0, 0, 0, uintptr(weight), 0, 0, 0, 1, 0, 0, 5, 0, uintptr(unsafe.Pointer(wide("Segoe UI"))))
	return r
}
func doInstall(mask int) setupResult {
	var b bytes.Buffer
	fmt.Fprintln(&b, "HNL CAD MCP Pro 0.4.6 TEST", time.Now().Format(time.RFC3339))
	fmt.Fprintln(&b, "Registry:", cadVersions())
	fmt.Fprintln(&b, "Selected AI mask:", mask)
	err := installSelectedFrom(mask, setupPayload, &b)
	code := 0
	if err != nil {
		var opt optionalConfigError
		code = 1
		if errors.As(err, &opt) {
			code = 2
		}
		fmt.Fprintln(&b, "ERROR:", err)
	}
	fmt.Fprintln(&b, "Exit:", code)
	if e := appendSetupLog(b.Bytes()); e != nil {
		fmt.Fprintln(&b, "Không lưu được nhật ký:", e)
	}
	return setupResult{code, b.String()}
}
func proc(h uintptr, m uint32, w, l uintptr) uintptr {
	switch m {
	case 0x111: // WM_COMMAND
		if w>>16 != 0 {
			return 0
		}
		switch w & 0xffff {
		case 101:
			if busy {
				return 0
			}
			mask := 0
			for i, c := range checks {
				if u("SendMessageW", c, 0xf0, 0, 0) == 1 {
					mask |= 1 << i
				}
			}
			if u("MessageBoxW", h, uintptr(unsafe.Pointer(wide("Hãy đóng AutoCAD và HNL CAD MCP đang chạy. Nếu chọn cấu hình AI, đóng ứng dụng AI tương ứng. Tiếp tục cài?"))), uintptr(unsafe.Pointer(wide("Xác nhận cài đặt"))), 0x21) != 1 {
				return 0
			}
			busy = true
			enable(installButton, false)
			enable(openButton, false)
			for _, c := range checks {
				enable(c, false)
			}
			text(status, "Đang cài đặt và kiểm tra từng file...")
			if progress != 0 {
				u("SendMessageW", progress, 0x40a, 1, 40)
			}
			text(labelLog, "Đang xử lý...")
			go func() { r := doInstall(mask); results <- r; u("PostMessageW", h, doneMessage, 0, 0) }()
		case 102:
			p := filepath.Join(os.Getenv("APPDATA"), "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle", "Contents")
			c := exec.Command(filepath.Join(os.Getenv("SystemRoot"), "explorer.exe"), p)
			if e := c.Start(); e != nil {
				message(e.Error(), 0x10)
			} else {
				go c.Wait()
			}
		case 103:
			if !busy {
				u("DestroyWindow", h)
			}
		case 104:
			if _, e := os.Stat(logPath); e != nil {
				message("Chưa có nhật ký. Hãy bấm Cài đặt trước.", 0x40)
			} else {
				c := exec.Command(filepath.Join(os.Getenv("SystemRoot"), "System32", "notepad.exe"), logPath)
				if e = c.Start(); e != nil {
					message(e.Error(), 0x10)
				} else {
					go c.Wait()
				}
			}
		}
		return 0
	case doneMessage:
		r := <-results
		if progress != 0 {
			u("SendMessageW", progress, 0x40a, 0, 0)
		}
		busy = false
		enable(installButton, true)
		for _, c := range checks {
			enable(c, true)
		}
		text(labelLog, strings.ReplaceAll(r.message, "\n", "\r\n"))
		switch r.code {
		case 0:
			text(status, "Đã cài file. Mở AutoCAD rồi gõ HNLCADAI.")
			enable(openButton, true)
		case 2:
			text(status, "Đã cài CAD; một số cấu hình AI bị bỏ qua. Xem nhật ký.")
			enable(openButton, true)
		default:
			text(status, "Cài chưa thành công. Mở nhật ký để kiểm tra lỗi.")
		}
		return 0
	case 0x10: // WM_CLOSE
		if !busy {
			u("DestroyWindow", h)
		}
		return 0
	case 2:
		u("PostQuitMessage", 0)
		return 0
	}
	return u("DefWindowProcW", h, uintptr(m), w, l)
}
func gui() error {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()
	if os.Getenv("LOCALAPPDATA") == "" {
		return errors.New("Thiếu LOCALAPPDATA của tài khoản Windows")
	}
	dir := filepath.Join(os.Getenv("LOCALAPPDATA"), "HNL", "CAD MCP Pro", "logs")
	if e := os.MkdirAll(dir, 0700); e != nil {
		return e
	}
	logPath = filepath.Join(dir, "setup-0.4.6.log")
	if e := appendSetupLog([]byte("Native setup started: " + time.Now().Format(time.RFC3339) + "\n")); e != nil {
		return e
	}
	// Let Windows scale this classic fixed-layout window.
	instance, _, _ = kernel32.NewProc("GetModuleHandleW").Call(0)
	icon := u("LoadIconW", instance, 1)
	if icon == 0 {
		icon = u("LoadIconW", 0, 32512)
	}
	cursor := u("LoadCursorW", 0, 32512)
	wc := wndClass{proc: syscall.NewCallback(proc), instance: instance, icon: icon, cursor: cursor, background: 6, name: windowClass}
	if u("RegisterClassW", uintptr(unsafe.Pointer(&wc))) == 0 {
		return errors.New("Không đăng ký được cửa sổ Win32")
	}
	// Fixed layout at 96 logical DPI.
	hwnd = u("CreateWindowExW", 0, uintptr(unsafe.Pointer(windowClass)), uintptr(unsafe.Pointer(wide("HNL Tool – CAD MCP Pro | Cài đặt 0.4.6 TEST"))), 0x00ca0000, 0x80000000, 0x80000000, 740, 638, 0, 0, instance, 0)
	if hwnd == 0 {
		return errors.New("Không tạo được cửa sổ Win32")
	}
	font = makeFont(16, 400)
	headerFont = makeFont(26, 600)
	if font != 0 {
		defer gdi32.NewProc("DeleteObject").Call(font)
	}
	if headerFont != 0 {
		defer gdi32.NewProc("DeleteObject").Call(headerFont)
	}
	ic := ctrl("STATIC", "", 3, 0, 20, 16, 48, 48, 0)
	u("SendMessageW", ic, 0x170, icon, 0)
	title := ctrl("STATIC", "HNL Tool – CAD MCP Pro", 0, 0, 82, 14, 610, 36, 0)
	u("SendMessageW", title, 0x30, headerFont, 1)
	ctrl("STATIC", "Bộ cài Windows • 0.4.6 TEST • Palette .NET • AutoCAD 2023/2024", 0, 0, 82, 52, 610, 25, 0)
	ctrl("STATIC", "01 / AutoCAD được phát hiện (Registry)", 0, 0, 22, 91, 690, 24, 0)
	ctrl("EDIT", cadVersions(), 0x800|4|0x200000, 0x200, 22, 118, 682, 65, 0)
	ctrl("STATIC", "02 / Cấu hình AI tùy chọn (bỏ chọn nếu chưa cài AI client)", 0, 0, 22, 196, 690, 24, 0)
	for i, n := range []string{"Claude Desktop", "Gemini CLI", "Codex local"} {
		checks[i] = ctrl("BUTTON", n, 3|0x10000, 0, 22+225*i, 224, 210, 30, 110+i)
	}
	ctrl("STATIC", "03 / Nhật ký cài đặt", 0, 0, 22, 270, 690, 23, 0)
	labelLog = ctrl("EDIT", "Sẵn sàng. Đóng AutoCAD và HNL CAD MCP trước khi cài.\r\nSau khi cài, mở AutoCAD và gõ HNLCADAI. Không cần lưu DWG. Palette DLL được biên dịch theo CAD đã cài.\r\nKhông thay đổi thiết lập bảo mật Windows hoặc AutoCAD.", 0x800|4|0x200000|0x40, 0x200, 22, 298, 682, 165, 0)
	// Optional native progress control; installation still works if unavailable.
	cc := struct{ size, classes uint32 }{8, 0x20}
	if r, _, _ := syscall.NewLazyDLL("comctl32.dll").NewProc("InitCommonControlsEx").Call(uintptr(unsafe.Pointer(&cc))); r != 0 {
		progress = u("CreateWindowExW", 0, uintptr(unsafe.Pointer(wide("msctls_progress32"))), 0, 0x50000008, 22, 473, 682, 12, hwnd, 0, instance, 0)
	}
	status = ctrl("STATIC", "Chưa cài đặt • Chưa nghiệm thu runtime", 0, 0, 22, 497, 682, 27, 0)
	ctrl("BUTTON", "Đóng", 0|0x10000, 0, 22, 540, 90, 36, 103)
	ctrl("BUTTON", "Mở nhật ký", 0|0x10000, 0, 124, 540, 145, 36, 104)
	openButton = ctrl("BUTTON", "Thư mục plugin", 0|0x10000, 0, 370, 540, 160, 36, 102)
	enable(openButton, false)
	installButton = ctrl("BUTTON", "Cài / sửa chữa", 1|0x10000, 0, 542, 540, 162, 36, 101)
	u("ShowWindow", hwnd, 5)
	u("UpdateWindow", hwnd)
	var message msg
	for {
		r := int32(u("GetMessageW", uintptr(unsafe.Pointer(&message)), 0, 0, 0))
		if r == 0 {
			break
		}
		if r == -1 {
			return errors.New("Lỗi vòng lặp cửa sổ")
		}
		if u("IsDialogMessageW", hwnd, uintptr(unsafe.Pointer(&message))) == 0 {
			u("TranslateMessage", uintptr(unsafe.Pointer(&message)))
			u("DispatchMessageW", uintptr(unsafe.Pointer(&message)))
		}
	}
	return nil
}
func main() {
	defer func() {
		if r := recover(); r != nil {
			reportStartupError(fmt.Sprint(r))
		}
	}()
	if e := gui(); e != nil {
		reportStartupError(e.Error())
	}
}

func appendSetupLog(b []byte) error {
	if logPath == "" {
		return errors.New("Log path unavailable")
	}
	f, e := os.OpenFile(logPath, os.O_CREATE|os.O_APPEND|os.O_WRONLY, 0600)
	if e != nil {
		return e
	}
	if _, e = f.Write(b); e != nil {
		f.Close()
		return e
	}
	return f.Close()
}
func reportStartupError(s string) {
	_ = appendSetupLog([]byte("Startup error: " + s + "\n"))
	message(s, 0x10)
}
