package main

import (
	"context"
	"crypto/rand"
	_ "embed"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net"
	"net/http"
	"os/exec"
	"runtime"
	"strings"
	"sync"
	"time"
)

//go:embed ui.html
var uiHTML string

//go:embed assets/HNL-VXT-EXE-Logo.png
var logoPNG []byte

type uiSession struct {
	mu       sync.Mutex
	plan     M
	units    any
	expires  time.Time
	id       string
	call     func(string, M) (any, error)
	generate func(context.Context, AIInput, any) (M, error)
}

func token() string {
	var b [32]byte
	if _, e := rand.Read(b[:]); e != nil {
		panic(e)
	}
	return hex.EncodeToString(b[:])
}
func (s *uiSession) info() (M, error) {
	v, e := s.call("cad_info", M{})
	if e != nil {
		return nil, e
	}
	m, ok := v.(map[string]any)
	if !ok || !str(m["drawing"], 4096) || m["insunits"] == nil {
		return nil, errors.New("CAD không trả về DWG/đơn vị hợp lệ")
	}
	return m, nil
}
func (s *uiSession) handler(host, secret string) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Cache-Control", "no-store")
		w.Header().Set("X-Content-Type-Options", "nosniff")
		w.Header().Set("Referrer-Policy", "no-referrer")
		w.Header().Set("Content-Security-Policy", "default-src 'none'; img-src 'self'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'")
		if r.Host != host {
			http.Error(w, "Invalid host", 403)
			return
		}
		if r.Method == "GET" && r.URL.Path == "/" {
			w.Header().Set("Content-Type", "text/html; charset=utf-8")
			io.WriteString(w, strings.ReplaceAll(uiHTML, "HNL_SESSION_TOKEN", secret))
			return
		}
		if r.Method == "GET" && r.URL.Path == "/logo.png" {
			w.Header().Set("Content-Type", "image/png")
			w.Write(logoPNG)
			return
		}
		if r.Method != "POST" || r.Header.Get("Origin") != "http://"+host || r.Header.Get("X-HNL-Token") != secret || r.Header.Get("Content-Type") != "application/json" {
			http.Error(w, "Forbidden", 403)
			return
		}
		w.Header().Set("Content-Type", "application/json")
		send := func(v any, e error) {
			if e != nil {
				json.NewEncoder(w).Encode(M{"ok": false, "error": e.Error()})
			} else {
				json.NewEncoder(w).Encode(M{"ok": true, "result": v})
			}
		}
		s.mu.Lock()
		defer s.mu.Unlock()
		switch r.URL.Path {
		case "/info":
			v, e := s.info()
			send(v, e)
		case "/plan":
			s.plan = nil
			s.id = ""
			var in AIInput
			d := json.NewDecoder(http.MaxBytesReader(w, r.Body, 65536))
			if d.Decode(&in) != nil {
				send(nil, errors.New("Yêu cầu không hợp lệ"))
				return
			}
			info, e := s.info()
			if e != nil {
				send(nil, e)
				return
			}
			p, e := s.generate(r.Context(), in, info["insunits"])
			if e != nil {
				send(nil, e)
				return
			}
			if p["message"] != nil {
				send(p, nil)
				return
			}
			p["drawing"] = info["drawing"]
			if e = validate("cad_draw", p); e != nil {
				send(nil, e)
				return
			}
			s.plan = p
			s.units = info["insunits"]
			s.id = token()
			s.expires = time.Now().Add(5 * time.Minute)
			send(M{"id": s.id, "plan": p, "units": s.units}, nil)
		case "/apply":
			var in struct{ ID string }
			if json.NewDecoder(http.MaxBytesReader(w, r.Body, 4096)).Decode(&in) != nil || s.plan == nil || in.ID != s.id || time.Now().After(s.expires) {
				send(nil, errors.New("Kế hoạch hết hạn hoặc đã dùng. Tạo kế hoạch mới."))
				return
			}
			p := s.plan
			s.plan = nil
			s.id = ""
			info, e := s.info()
			if e != nil {
				send(nil, e)
				return
			}
			if info["drawing"] != p["drawing"] || fmt.Sprint(info["insunits"]) != fmt.Sprint(s.units) {
				send(nil, errors.New("DWG hoặc đơn vị đã thay đổi. Tạo kế hoạch mới."))
				return
			}
			p["expected_units"] = s.units
			v, e := s.call("cad_draw", p)
			send(v, e)
		default:
			send(nil, errors.New("Unknown action"))
		}
	})
}
func runUI() error {
	l, e := net.Listen("tcp4", "127.0.0.1:0")
	if e != nil {
		return e
	}
	host := l.Addr().String()
	s := &uiSession{call: backend, generate: func(ctx context.Context, in AIInput, u any) (M, error) {
		p, ok := providers[in.Provider]
		if !ok {
			return nil, errors.New("Nhà cung cấp không hỗ trợ")
		}
		return aiPlan(ctx, aiHTTP, p, in, u)
	}}
	srv := &http.Server{Handler: s.handler(host, token()), ReadHeaderTimeout: 5 * time.Second, ReadTimeout: 15 * time.Second, WriteTimeout: 220 * time.Second, IdleTimeout: 30 * time.Second, MaxHeaderBytes: 16384}
	url := "http://" + host
	fmt.Println("HNL CAD AI:", url, "\nĐóng cửa sổ này để ngắt AI.")
	if runtime.GOOS == "windows" {
		cmd := exec.Command("rundll32.exe", "url.dll,FileProtocolHandler", url)
		if e = cmd.Start(); e == nil {
			go cmd.Wait()
		}
	}
	return srv.Serve(l)
}
