package main

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"net/url"
	"strings"
	"time"
)

type provider struct{ URL, Kind string }

var providers = map[string]provider{
	"Ollama":   {"http://127.0.0.1:11434/api/chat", "ollama"},
	"OpenAI":   {"https://api.openai.com/v1/chat/completions", "compatible"},
	"Gemini":   {"https://generativelanguage.googleapis.com/v1beta/models/", "gemini"},
	"Claude":   {"https://api.anthropic.com/v1/messages", "claude"},
	"Grok":     {"https://api.x.ai/v1/chat/completions", "compatible"},
	"DeepSeek": {"https://api.deepseek.com/chat/completions", "compatible"},
}
var aiHTTP = &http.Client{Timeout: 100 * time.Second, Transport: &http.Transport{Proxy: nil}, CheckRedirect: func(*http.Request, []*http.Request) error { return errors.New("Redirect blocked") }}

type AIInput struct{ Provider, Model, Key, Prompt string }

func aiPlan(ctx context.Context, c *http.Client, p provider, in AIInput, units any) (M, error) {
	in.Key = normalizeKey(in.Key)
	in.Model = strings.TrimSpace(in.Model)
	ctx, cancel := context.WithTimeout(ctx, 100*time.Second)
	defer cancel()
	if !str(in.Model, 200) || (len(strings.TrimSpace(in.Prompt)) == 0 || len(in.Prompt) > 12000 || strings.ContainsRune(in.Prompt, 0)) || len(in.Key) > 4096 || strings.ContainsAny(in.Key, "\r\n") {
		return nil, errors.New("Model, câu lệnh hoặc API key không hợp lệ")
	}
	if p.Kind != "ollama" && strings.TrimSpace(in.Key) == "" {
		return nil, errors.New("Nhập API key của nhà cung cấp")
	}
	spec, _ := json.Marshal(toolsList()[2]["inputSchema"])
	system := fmt.Sprintf("You are a Vietnamese CAD drawing planner. Return ONLY one JSON object with keys shapes, optional layer, or only message if unclear. Do not output drawing identity, code, commands, markdown or external URLs. Ask in Vietnamese if dimensions or location are missing; use WCS 2D, native drawing units (AutoCAD INSUNITS=%v; 4=mm, 6=m, 0=unspecified). If units are unspecified and conversion is needed, ask. Never guess conversions. Max 100 shapes. Geometry schema (ignore drawing property; app adds it): %s. Existing layer only. No erase, save or editing existing entities. If the request exceeds one batch, return a message in Vietnamese with short ordered feasible stages and ask which stage and dimensions to use. Never silently omit requested work or invent engineering details. Native Palette may add presentation layers, rectangle dimensions and a schematic frame after confirmation; do not claim these are technical design or paper layouts.", units, spec)
	msgs := []M{{"role": "system", "content": system}, {"role": "user", "content": in.Prompt}}
	body := M{"model": in.Model, "messages": msgs, "stream": false}
	if p.Kind == "ollama" {
		body["format"] = "json"
	} else if p.Kind == "claude" {
		body = M{"model": in.Model, "system": system, "messages": msgs[1:], "max_tokens": 4096}
	}
	endpoint := p.URL
	if p.Kind == "gemini" {
		model := strings.TrimPrefix(in.Model, "models/")
		if model == "" || strings.ContainsAny(model, "/\\?#") {
			return nil, errors.New("Tên model Gemini không hợp lệ")
		}
		endpoint += url.PathEscape(model) + ":generateContent"
		body = M{"systemInstruction": M{"parts": []M{{"text": system}}}, "contents": []M{{"role": "user", "parts": []M{{"text": in.Prompt}}}}, "generationConfig": M{"responseMimeType": "application/json"}}
	}
	raw, e := sendPlanRequest(ctx, c, p, endpoint, in.Key, body)
	if e != nil && p.Kind == "gemini" {
		var failure *apiFailure
		if errors.As(e, &failure) && failure.status == 400 && failure.category == "JSON_MODE_UNSUPPORTED" {
			// Same model and same constraints; no automatic retry for auth, quota, or unknown 400.
			delete(body, "generationConfig")
			raw, e = sendPlanRequest(ctx, c, p, endpoint, in.Key, body)
		}
	}
	if e != nil {
		return nil, fmt.Errorf("Tạo kế hoạch: %w", e)
	}
	var r struct {
		Message    struct{ Content string }
		Choices    []struct{ Message struct{ Content string } }
		Content    []struct{ Type, Text string }
		Candidates []struct {
			Content struct {
				Parts []struct {
					Text    string
					Thought bool
				}
			}
		}
	}
	if json.Unmarshal(raw, &r) != nil {
		return nil, errors.New("Phản hồi AI không hợp lệ")
	}
	s := r.Message.Content
	if len(r.Choices) > 0 {
		s = r.Choices[0].Message.Content
	}
	if p.Kind == "claude" {
		s = ""
		for _, b := range r.Content {
			if b.Type == "text" {
				s += b.Text
			}
		}
	}
	if p.Kind == "gemini" && len(r.Candidates) > 0 {
		s = ""
		for _, part := range r.Candidates[0].Content.Parts {
			if !part.Thought {
				s += part.Text
			}
		}
	}
	s = strings.TrimSpace(s)
	if strings.HasPrefix(s, "```json") && strings.HasSuffix(s, "```") {
		s = strings.TrimSpace(strings.TrimSuffix(strings.TrimPrefix(s, "```json"), "```"))
	}
	var plan M
	if json.Unmarshal([]byte(s), &plan) != nil || plan == nil {
		return nil, errors.New("AI chưa trả về kế hoạch JSON hợp lệ; hãy diễn đạt lại")
	}
	if only(plan, "message") && str(plan["message"], 4000) {
		return plan, nil
	}
	if !only(plan, "shapes", "layer") {
		return nil, errors.New("AI trả về trường ngoài phạm vi cho phép")
	}
	plan["drawing"] = "validation.dwg"
	e = validate("cad_draw", plan)
	delete(plan, "drawing")
	if e != nil {
		return nil, e
	}
	return plan, nil
}

func sendPlanRequest(ctx context.Context, c *http.Client, p provider, endpoint, key string, body M) ([]byte, error) {
	raw, e := json.Marshal(body)
	if e != nil {
		return nil, e
	}
	req, e := http.NewRequestWithContext(ctx, "POST", endpoint, bytes.NewReader(raw))
	if e != nil {
		return nil, errors.New("Không tạo được yêu cầu AI.")
	}
	req.Header.Set("Content-Type", "application/json")
	apiAuth(req, p.Kind, key)
	resp, e := c.Do(req)
	if e != nil {
		return nil, errors.New("Không kết nối được AI. Kiểm tra mạng, Ollama hoặc thời gian chờ.")
	}
	defer resp.Body.Close()
	if resp.StatusCode != 200 {
		raw, _ = io.ReadAll(io.LimitReader(resp.Body, 65536))
		return nil, apiError(resp.StatusCode, raw)
	}
	raw, e = io.ReadAll(io.LimitReader(resp.Body, (2<<20)+1))
	if e != nil {
		return nil, e
	}
	if len(raw) > 2<<20 {
		return nil, errors.New("Phản hồi AI vượt giới hạn.")
	}
	return raw, nil
}
