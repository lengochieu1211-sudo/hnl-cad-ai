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

// Offline reference catalog, not proof of account access or model installation.
// Public docs checked 2026-12-15; refresh from provider after authentication.
// https://ai.google.dev/gemini-api/docs/models
// https://developers.openai.com/api/docs/models
// https://platform.claude.com/docs/en/models/overview
// https://docs.x.ai/developers/models
// https://api-docs.deepseek.com/api/create-chat-completion/
var referenceModels = map[string][]string{
	"Gemini":   {"gemini-3.8-flash", "gemini-3.6-flash", "gemini-3.5-flash", "gemini-3.5-flash-lite", "gemini-3.1-flash-lite", "gemini-3.1-pro-preview"},
	"OpenAI":   {"gpt-6-luna", "gpt-6.2-sol", "gpt-6.2-astra", "gpt-6.1-terra", "gpt-6.3-astra", "gpt-5.6-sol", "gpt-5.6-terra", "gpt-5.6-luna"},
	"Claude":   {"claude-sonnet-5-5", "claude-opus-5-5", "claude-haiku-5-5", "claude-fable-5-2"},
	"Grok":     {"grok-4.5"},
	"DeepSeek": {"deepseek-flash", "deepseek-v4-pro", "deepseek-v4-flash"},
	"Ollama":   {"qwen2.5:3b", "qwen2.5:7b", "llama3.2:3b", "qwen3:4b", "qwen3:8b", "gemma3:4b", "deepseek-r1:7b"},
}

func discoverModels(ctx context.Context, c *http.Client, name string, p modelSpec, key string) (ids []string, source, notice string) {
	ref := append([]string(nil), referenceModels[name]...)
	if p.Kind != "ollama" && normalizeKey(key) == "" {
		return ref, "reference", "Model tham khảo, chưa xác thực. Nhập key để tải từ API."
	}
	ids, err := listModels(ctx, c, p, key)
	if err != nil {
		return ref, "reference", "" + err.Error() + " | Model tham khảo."
	}
	if len(ids) == 0 {
		if p.Kind == "ollama" {
			return ref, "reference", "Ollama chưa có model cài đặt; đây là tên tham khảo, cần ollama pull trước khi dùng."
		}
		return ref, "reference", "API không trả model phù hợp; danh sách tham khảo chưa xác thực."
	}
	if p.Kind == "ollama" {
		return ids, "local", "Model Ollama đã cài."
	}
	return ids, "api", "Model từ API. Nhấn Thử AI."
}

func normalizeKey(key string) string {
	key = strings.Trim(strings.TrimSpace(key), "\ufeff\u200b")
	key = strings.TrimSpace(key)
	if len(key) >= 2 && ((key[0] == '"' && key[len(key)-1] == '"') || (key[0] == 39 && key[len(key)-1] == 39)) {
		key = strings.TrimSpace(strings.Trim(strings.TrimSpace(key[1:len(key)-1]), "\ufeff\u200b"))
	}
	return key
}
func providerKey(name, key string) string {
	if key = normalizeKey(key); key != "" {
		return key
	}
	key = normalizeKey(os.Getenv(map[string]string{"OpenAI": "OPENAI_API_KEY", "Claude": "ANTHROPIC_API_KEY", "Gemini": "GEMINI_API_KEY", "Grok": "XAI_API_KEY", "DeepSeek": "DEEPSEEK_API_KEY"}[name]))
	if key == "" && name == "Gemini" {
		key = normalizeKey(os.Getenv("GOOGLE_API_KEY"))
	}
	return key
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

// Only fixed, allowlisted diagnostics are returned. Provider text is used for
// classification, never copied into logs/UI (it may contain keys or prompts).
type apiFailure struct {
	status                int
	category, explanation string
}

func (e *apiFailure) Error() string {
	return fmt.Sprintf("AI HTTP %d [%s]: %s", e.status, e.category, e.explanation)
}
func apiError(status int, raw []byte) error {
	var x struct {
		Error struct {
			Code                  any
			Status, Type, Message string
			Details               []struct {
				Reason          string
				FieldViolations []struct{ Field, Description string }
			}
		}
	}
	_ = json.Unmarshal(raw, &x)
	e := &apiFailure{status, "REQUEST_REJECTED", "Yêu cầu bị từ chối. Kiểm tra key và model; thử tải danh sách model trước."}
	switch status {
	case 401, 403:
		e.category = "AUTH_OR_PERMISSION"
		e.explanation = "API key không hợp lệ hoặc tài khoản không có quyền."
	case 404:
		e.category = "MODEL_NOT_FOUND"
		e.explanation = "Model hoặc endpoint không tồn tại/không còn được cấp quyền. Tải lại danh sách."
	case 402:
		e.category = "BILLING"
		e.explanation = "Tài khoản API cần kiểm tra số dư hoặc thanh toán."
	case 413:
		e.category = "REQUEST_TOO_LARGE"
		e.explanation = "Yêu cầu vượt kích thước cho phép."
	case 429:
		e.category = "QUOTA"
		e.explanation = "Vượt hạn mức hoặc giới hạn tốc độ."
	case 500, 502, 503, 504:
		e.category = "SERVER_ERROR"
		e.explanation = "Máy chủ AI đang lỗi hoặc quá tải."
	}
	msg := strings.ToLower(x.Error.Message)
	for _, d := range x.Error.Details {
		switch d.Reason {
		case "API_KEY_INVALID":
			e.category = "API_KEY_INVALID"
			e.explanation = "API key bị máy chủ từ chối. Với Gemini, kiểm tra hoặc tạo Auth key mới tại Google AI Studio."
			return e
		case "API_KEY_SERVICE_BLOCKED", "API_KEY_HTTP_REFERRER_BLOCKED", "API_KEY_IP_ADDRESS_BLOCKED", "SERVICE_DISABLED", "ACCESS_TOKEN_TYPE_UNSUPPORTED", "API_KEY_EXPIRED":
			e.category = d.Reason
			e.explanation = "Kiểm tra loại key, quyền và giới hạn API trong dự án của nhà cung cấp."
			return e
		}
		for _, v := range d.FieldViolations {
			msg += " " + strings.ToLower(v.Field+" "+v.Description)
		}
	}
	if strings.Contains(msg, "api key not valid") || strings.Contains(msg, "invalid api key") || strings.Contains(msg, "api key is invalid") || strings.Contains(msg, "incorrect api key") {
		e.category = "API_KEY_INVALID"
		e.explanation = "API key bị máy chủ từ chối. Kiểm tra key chính thức của nhà cung cấp."
		return e
	}
	if x.Error.Status == "FAILED_PRECONDITION" {
		e.category = "FAILED_PRECONDITION"
		e.explanation = "Tài khoản, khu vực hoặc điều kiện sử dụng chưa đáp ứng."
		return e
	}
	if status == 400 {
		// Retry only a positively identified unsupported optional JSON MIME setting.
		mime := strings.Contains(msg, "responsemimetype") || strings.Contains(msg, "response_mime_type") || strings.Contains(msg, "mime type") || strings.Contains(msg, "mimetype") || strings.Contains(msg, "application/json")
		unsupported := strings.Contains(msg, "not support") || strings.Contains(msg, "unsupported") || strings.Contains(msg, "unknown name") || strings.Contains(msg, "not allowed")
		if mime && unsupported {
			e.category = "JSON_MODE_UNSUPPORTED"
			e.explanation = "Model không hỗ trợ chế độ JSON bắt buộc."
			return e
		}
		if x.Error.Status == "INVALID_ARGUMENT" {
			e.category = "INVALID_ARGUMENT"
			e.explanation = "Máy chủ báo tham số không hợp lệ nhưng không xác định được trường lỗi. Nếu tải model thành công, thử model văn bản khác."
		}
	}
	return e
}
func geminiTextCandidate(id string) bool {
	n := strings.ToLower(id)
	for _, term := range []string{"image", "imagen", "audio", "tts", "live", "embedding", "embed-", "veo", "lyria", "robotics", "computer-use", "aqa", "deep-research"} {
		if strings.Contains(n, term) {
			return false
		}
	}
	return strings.HasPrefix(n, "gemini-") || strings.HasPrefix(n, "gemma-")
}
func listModels(ctx context.Context, c *http.Client, p modelSpec, key string) ([]string, error) {
	key = normalizeKey(key)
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
			return nil, fmt.Errorf("Tải danh sách model: %w", apiError(resp.StatusCode, raw))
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
			// Provider model names are untrusted; never expose an echoed key
			// in the catalogue or allow it to become a saved model choice.
			if key != "" && p.Kind != "ollama" && strings.Contains(id, key) {
				return
			}
			if str(id, 200) && !strings.ContainsAny(id, "\r\n") {
				seen[id] = true
			}
		}
		for _, m := range x.Models {
			if p.Kind == "gemini" {
				for _, method := range m.SupportedGenerationMethods {
					if method == "generateContent" {
						id := strings.TrimPrefix(m.Name, "models/")
						if geminiTextCandidate(id) {
							add(id)
						}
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
	raw, e := io.ReadAll(io.LimitReader(r, 1500001))
	if e != nil || len(raw) > 1500000 {
		return errors.New("Invalid request")
	}
	var in struct {
		Action, Provider, Model, Key, Prompt string
		Units                                int
		History                              []ChatTurn
		Selection                            []SelectionEntity
		Attachment                           *RequestAttachment
	}
	// .NET Framework stdin may emit an optional UTF-8 preamble.
	raw = []byte(strings.TrimPrefix(string(raw), "\ufeff"))
	if json.Unmarshal(raw, &in) != nil {
		return errors.New("Invalid JSON")
	}
	if in.Attachment==nil&&len(raw)>65536{return errors.New("Invalid request")}
	if in.Attachment!=nil&&in.Action!="plan"{return errors.New("Tệp chỉ hỗ trợ lập kế hoạch")}
	verified:=false
	if in.Selection != nil && in.Action != "plan" { return errors.New("Vùng chọn chỉ hỗ trợ lập kế hoạch") }
	var result any
	var err error
	modelSource, modelNotice := "", ""
	switch in.Action {
	case "desktop_status":
		result = desktopStatus()
	case "models":
		if in.Provider == "Demo" {
			result = []string{"offline-test"}
			modelSource, modelNotice = "demo", "Demo offline."
		} else if p, ok := modelEndpoints[in.Provider]; ok {
			k := providerKey(in.Provider, in.Key)
			result, modelSource, modelNotice = discoverModels(context.Background(), aiHTTP, in.Provider, p, k)
			if p.Kind != "ollama" {
				keySource := "Không có key"
				if normalizeKey(in.Key) != "" {
					keySource = "Key nhập tay"
				} else if k != "" {
					keySource = "Key từ môi trường"
				}
				modelNotice = keySource + " | " + modelNotice
			}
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
			result, err = cadGenerate(context.Background(), AIInput{Provider: in.Provider, Model: in.Model, Key: in.Key, Prompt: in.Prompt, NativePalette: true, History: in.History, Selection: in.Selection, Attachment: in.Attachment, ProviderVerified: &verified}, in.Units)
		}
	default:
		err = errors.New("Lệnh không hợp lệ")
	}
	out := M{"ok": err == nil, "result": result, "version": version}
	if verified&&err==nil{out["provider_verified"]=true}
	if err != nil {
		out["error"] = err.Error()
	}
	if modelSource != "" {
		out["model_source"] = modelSource
		out["model_notice"] = modelNotice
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
