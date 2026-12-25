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
	snapshot uiCADContext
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
// A bounded COM context check, not an event-backed DWG revision. The native
// Palette remains the recommended choice for revision-sensitive editing.
type uiCADContext struct {
	Drawing string `json:"drawing"`
	Units float64 `json:"insunits"`
	Layer string `json:"current_layer"`
	Entities float64 `json:"model_entities"`
	DBMod float64 `json:"dbmod"`
	TileMode float64 `json:"tilemode"`
}

func uiContextInt(v any, max float64) (float64, bool) {
	n, ok := v.(float64) // real bridge JSON numbers are float64
	return n, ok && n >= 0 && n <= max && n == float64(int64(n))
}

func parseUIContext(v any) (uiCADContext, error) {
	m, ok := v.(M)
	if !ok || !str(m["drawing"], 4096) || !str(m["current_layer"], 1024) {
		return uiCADContext{}, errors.New("CAD không trả về DWG/layer hợp lệ")
	}
	units, u := uiContextInt(m["insunits"], 24)
	entities, n := uiContextInt(m["model_entities"], 2147483647)
	dbmod, d := uiContextInt(m["dbmod"], 32767)
	tile, t := uiContextInt(m["tilemode"], 1)
	if !u || !n || !d || !t || tile != 1 {
		return uiCADContext{}, errors.New("Chuyển CAD sang Model và kiểm tra ngữ cảnh trước khi lập kế hoạch")
	}
	return uiCADContext{m["drawing"].(string), units, m["current_layer"].(string), entities, dbmod, tile}, nil
}

func (s *uiSession) info() (uiCADContext, error) {
	v, e := s.call("cad_ui_context", M{})
	if e != nil {
		return uiCADContext{}, e
	}
	return parseUIContext(v)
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
			// Keep the public read-only information contract and display fields.
			v, e := s.call("cad_info", M{})
			if m, ok := v.(M); e == nil && (!ok || !str(m["drawing"], 4096) || m["insunits"] == nil) {
				e = errors.New("CAD không trả về DWG/đơn vị hợp lệ")
			}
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
			p, e := s.generate(r.Context(), in, info.Units)
			if e != nil {
				send(nil, e)
				return
			}
			if p["message"] != nil {
				send(p, nil)
				return
			}
			p["drawing"] = info.Drawing
			if e = validate("cad_draw", p); e != nil {
				send(nil, e)
				return
			}
			// Recheck after AI latency, before exposing a writable plan.
			current, e := s.info()
			if e != nil {
				send(nil, e)
				return
			}
			if info != current {
				send(nil, errors.New("Ngữ cảnh DWG đã thay đổi trong khi AI xử lý. Tạo kế hoạch mới."))
				return
			}
			s.plan = p
			s.snapshot = info
			s.id = token()
			s.expires = time.Now().Add(5 * time.Minute)
			send(M{"id": s.id, "plan": p, "units": s.snapshot.Units}, nil)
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
			if info != s.snapshot {
				send(nil, errors.New("DWG, đơn vị, layer hoặc trạng thái Model đã thay đổi. Tạo kế hoạch mới."))
				return
			}
			p["expected_units"] = s.snapshot.Units
			p["expected_ui_context"] = s.snapshot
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
	// Opening the browser is optional; the printed loopback URL still works.
	// Platform helpers avoid searching PATH for a Windows executable.
	if e = openLocalBrowser(url); e != nil {
		fmt.Println("Không mở được trình duyệt tự động. Mở địa chỉ ở trên.")
	}
	return srv.Serve(l)
}
