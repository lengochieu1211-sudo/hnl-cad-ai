package main

import (
	"errors"
	"strings"
	"unicode/utf8"
)

// Complete question/answer or proposed-plan pairs, never executable commands or DWG data.
type ChatTurn struct{ User, Assistant string }

func validatedHistory(history []ChatTurn, key string) ([]ChatTurn, error) {
	if len(history) > 5 {
		return nil, errors.New("Lịch sử vượt 5 lượt trao đổi")
	}
	out := make([]ChatTurn, 0, len(history))
	total, rawTotal := 0, 0
	for _, h := range history {
		if !utf8.ValidString(h.User) || !utf8.ValidString(h.Assistant) || strings.ContainsRune(h.User, 0) || strings.ContainsRune(h.Assistant, 0) || strings.TrimSpace(h.User) == "" || strings.TrimSpace(h.Assistant) == "" || len(h.User) > 12000 || len(h.Assistant) > 12000 {
			return nil, errors.New("Lịch sử trao đổi không hợp lệ")
		}
		rawTotal += len(h.User) + len(h.Assistant)
		if rawTotal > 12000 {
			return nil, errors.New("Lịch sử vượt giới hạn nội dung")
		}
		if key != "" {
			h.User = strings.ReplaceAll(h.User, key, "[ẩn key]")
			h.Assistant = strings.ReplaceAll(h.Assistant, key, "[ẩn key]")
		}
		total += len(h.User) + len(h.Assistant)
		if total > 12000 {
			return nil, errors.New("Lịch sử vượt giới hạn nội dung")
		}
		out = append(out, h)
	}
	return out, nil
}
