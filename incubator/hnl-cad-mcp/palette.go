package main

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"net/url"
	"os"
	"sort"
	"strings"
	"time"
)

type modelSpec struct{ URL, Kind string }

var modelEndpoints = map[string]modelSpec{
	"Gemini":   {"https://generativelanguage.googleapis.com/v1beta/models?pageSize=100", "gemini"},
	"OpenAI":   {"https://api.openai.com/v1/models", "compatible"},
	"Claude":   {"https://api.anthropic.com/v1/models?limit=100", "claude"},
	"Grok":     {"https://api.x.ai/v1/models", "compatible"},
	"DeepSeek": {"https://api.deepseek.com/models", "compatible"},
	"Ollama":   {"http://127.0.0.1:11434/api/tags", "ollama"},
}

func providerKey(name, key string) string {
	if key != "" {
		return key
	}
	return os.Getenv(map[string]string{"OpenAI": "OPENAI_API_KEY", "Claude": "ANTHROPIC_API_KEY", "Gemini": "GEMINI_API_KEY", "Grok": "XAI_API_KEY", "DeepSeek": "DEEPSEEK_API_KEY"}[name])
}
func apiAuth(req *http.Request, kind, key string) {
	switch kind {
	case "gemini":
		req.Header.Set("x-goog-api-key", key)
	case "claude":
		req.Header.Set("x-api-key", key)
		req.Header.Set("anthropic-version", "2023-06-01")
	case "ollama":
	default:
		req.Header.Set("Authorization", "Bearer "+key)
	}
}

// Do not echo provider error bodies; they may contain credentials or prompts.
func apiError(status int, raw []byte) error {
	var x struct {
		Error struct {
			Code         any
			Status, Type string
		}
	}
	_ = json.Unmarshal(raw, &x)
	reason := "Yêu cầu không hợp lệ; kiểm tra model và tham số."
	switch status {
	case 401, 403:
		reason = "API key không hợp lệ hoặc tài khoản không có quyền."
	case 404:
		reason = "Model hoặc endpoint không tồn tại."
	case 402:
		reason = "Tài khoản API cần kiểm tra số dư hoặc thanh toán."
	case 413:
		reason = "Yêu cầu vượt kích thước cho phép."
	case 429:
		reason = "Vượt hạn mức hoặc giới hạn tốc độ."
	case 500, 502, 503, 504:
		reason = "Máy chủ AI đang lỗi hoặc quá tải."
	}
	if x.Error.Status == "FAILED_PRECONDITION" {
		reason = "Tài khoản, khu vực hoặc điều kiện sử dụng chưa đáp ứng."
	}
	if x.Error.Status == "INVALID_ARGUMENT" {
		reason = "Tham số, API key hoặc model không hợp lệ."
	}
	return fmt.Errorf("AI HTTP %d: %s", status, reason)
}
func listModels(ctx context.Context, c *http.Client, p modelSpec, key string) ([]string, error) {
	if p.Kind != "ollama" && (strings.TrimSpace(key) == "" || strings.ContainsAny(key, "\r\n") || len(key) > 4096) {
		return nil, errors.New("Nhập API key hợp lệ trước khi tải model.")
	}
	ctx, cancel := context.WithTimeout(ctx, 75*time.Second)
	defer cancel()
	base, e := url.Parse(p.URL)
	if e != nil {
		return nil, e
	}
	seen := map[string]bool{}
	token := ""
	for page := 0; page < 10; page++ {
		u := *base
		q := u.Query()
		if token != "" {
			if p.Kind == "gemini" {
				q.Set("pageToken", token)
			} else {
				q.Set("after_id", token)
			}
		}
		u.RawQuery = q.Encode()
		req, e := http.NewRequestWithContext(ctx, "GET", u.String(), nil)
		if e != nil {
			return nil, e
		}
		apiAuth(req, p.Kind, key)
		resp, e := c.Do(req)
		if e != nil {
			return nil, errors.New("Không tải được model. Kiểm tra mạng hoặc dịch vụ Ollama.")
		}
		raw, e := io.ReadAll(io.LimitReader(resp.Body, (2<<20)+1))
		resp.Body.Close()
		if e != nil {
			return nil, e
		}
		if resp.StatusCode != 200 {
			return nil, apiError(resp.StatusCode, raw)
		}
		if len(raw) > 2<<20 {
			return nil, errors.New("Danh sách model vượt giới hạn phản hồi.")
		}
		var x struct {
			Models []struct {
				Name, Model                string
				SupportedGenerationMethods []string
			}
			Data          []struct{ ID string }
			NextPageToken string
			HasMore       bool   `json:"has_more"`
			LastID        string `json:"last_id"`
		}
		if e = json.Unmarshal(raw, &x); e != nil {
			return nil, errors.New("Danh sách model không hợp lệ.")
		}
		add := func(id string) {
			if str(id, 200) && !strings.ContainsAny(id, "\r\n") {
				seen[id] = true
			}
		}
		for _, m := range x.Models {
			if p.Kind == "gemini" {
				for _, method := range m.SupportedGenerationMethods {
					if method == "generateContent" {
						add(strings.TrimPrefix(m.Name, "models/"))
						break
					}
				}
			} else if p.Kind == "ollama" {
				if m.Name != "" {
					add(m.Name)
				} else {
					add(m.Model)
				}
			}
		}
		for _, m := range x.Data {
			if p.Kind != "gemini" && p.Kind != "ollama" {
				add(m.ID)
			}
		}
		next := ""
		if p.Kind == "gemini" {
			next = x.NextPageToken
		} else if p.Kind == "claude" && x.HasMore {
			next = x.LastID
		}
		if p.Kind == "claude" && x.HasMore && next == "" {
			return nil, errors.New("Danh sách model thiếu mã trang tiếp theo.")
		}
		if next == "" {
			break
		}
		if next == token || page == 9 {
			return nil, errors.New("Danh sách model chưa đầy đủ; thử tải lại.")
		}
		token = next
	}
	ids := make([]string, 0, len(seen))
	for id := range seen {
		ids = append(ids, id)
	}
	sort.Strings(ids)
	return ids, nil
}
func paletteCLI(r io.Reader, w io.Writer) error {
	raw, e := io.ReadAll(io.LimitReader(r, 32769))
	if e != nil || len(raw) > 32768 {
		return errors.New("Invalid request")
	}
	var in struct {
		Action, Provider, Model, Key, Prompt string
		Units                                int
	}
	// .NET Framework stdin may emit an optional UTF-8 preamble.
	raw = []byte(strings.TrimPrefix(string(raw), "\ufeff"))
	if json.Unmarshal(raw, &in) != nil {
		return errors.New("Invalid JSON")
	}
	var result any
	var err error
	switch in.Action {
	case "models":
		if in.Provider == "Demo" {
			result = []string{"offline-test"}
		} else if p, ok := modelEndpoints[in.Provider]; ok {
			result, err = listModels(context.Background(), aiHTTP, p, providerKey(in.Provider, in.Key))
		} else {
			err = errors.New("Nhà cung cấp không hỗ trợ")
		}
	case "probe":
		if in.Provider == "Demo" {
			err = errors.New("Demo không phải kết nối AI thật.")
		} else {
			var plan M
			plan, err = cadGenerate(context.Background(), AIInput{Provider: in.Provider, Model: in.Model, Key: in.Key, Prompt: "Vẽ đúng một đường thẳng từ (0,0) đến (100,0), đơn vị bản vẽ. Không thêm đối tượng khác."}, 4)
			if err == nil {
				result, err = verifyProbe(plan)
			}
		}
	case "plan":
		if in.Units < 0 || in.Units > 24 {
			err = errors.New("Đơn vị bản vẽ không hỗ trợ")
		} else {
			result, err = cadGenerate(context.Background(), AIInput{Provider: in.Provider, Model: in.Model, Key: in.Key, Prompt: in.Prompt}, in.Units)
		}
	default:
		err = errors.New("Lệnh không hợp lệ")
	}
	out := M{"ok": err == nil, "result": result, "version": version}
	if err != nil {
		out["error"] = err.Error()
	}
	return json.NewEncoder(w).Encode(out)
}

// A successful list is not proof that the selected model can generate CAD geometry.
func verifyProbe(plan M) (M, error) {
	shapes, ok := plan["shapes"].([]any)
	if !ok || len(shapes) != 1 {
		return nil, errors.New("Model phản hồi nhưng chưa tạo đúng hình học kiểm tra.")
	}
	shape, ok := shapes[0].(M)
	if !ok || shape["kind"] != "line" {
		return nil, errors.New("Model chưa tạo đúng đường thẳng kiểm tra.")
	}
	a, aok := point(shape["start"])
	b, bok := point(shape["end"])
	if !aok || !bok || a != [2]float64{0, 0} || b != [2]float64{100, 0} {
		return nil, errors.New("Model trả tọa độ kiểm tra không đúng.")
	}
	return M{"verified": true}, nil
}
