package main

import (
	"errors"
	"fmt"
	"regexp"
	"strconv"
	"strings"
)

// Explicit, bounded grammar, not a general AI or command interpreter. All
// numbers are WCS drawing units; unsupported syntax fails the entire plan.
const offlineNum = `([+-]?[0-9]+(?:\.[0-9]+)?)`
const offlinePoint = `\(\s*` + offlineNum + `\s*,\s*` + offlineNum + `\s*\)`

var offlineLine = regexp.MustCompile(`^(?:vẽ\s+)?(?:đường thẳng|line)\s+từ\s*` + offlinePoint + `\s+đến\s*` + offlinePoint + `$`)
var offlineRect = regexp.MustCompile(`^(?:vẽ\s+)?(?:hình chữ nhật|rectangle|rectang)\s+từ\s*` + offlinePoint + `\s+đến\s*` + offlinePoint + `$`)
var offlineRectSize = regexp.MustCompile(`^(?:vẽ\s+)?hình chữ nhật\s+` + offlineNum + `\s*(?:x|×)\s*` + offlineNum + `\s+từ\s*` + offlinePoint + `$`)
var offlineCircle = regexp.MustCompile(`^(?:vẽ\s+)?(?:đường tròn|hình tròn|circle)\s+tâm\s*` + offlinePoint + `\s*,?\s*(?:bán kính|r)\s*` + offlineNum + `$`)
var offlineSplit = regexp.MustCompile(`[;\n]+`)

func offlinePlan(prompt string) (M, error) {
	if len(prompt) > 12000 || strings.ContainsRune(prompt, 0) || strings.TrimSpace(prompt) == "" {
		return nil, errors.New("Nhập câu lệnh HNL Offline hợp lệ.")
	}
	lines := offlineSplit.Split(strings.ReplaceAll(prompt, "\r\n", "\n"), -1)
	shapes := make([]any, 0, len(lines))
	for _, raw := range lines {
		line := strings.Join(strings.Fields(strings.ToLower(raw)), " ")
		if line == "" {
			continue
		}
		if len(shapes) >= 100 {
			return nil, errors.New("HNL Offline chỉ hỗ trợ tối đa 100 đối tượng mỗi kế hoạch.")
		}
		vals := func(m []string) ([]float64, error) {
			a := make([]float64, 0, len(m)-1)
			for _, v := range m[1:] {
				n, e := strconv.ParseFloat(v, 64)
				if e != nil {
					return nil, errors.New("Số không hợp lệ.")
				}
				if _, ok := num(n); !ok {
					return nil, errors.New("Tọa độ hoặc kích thước vượt phạm vi.")
				}
				a = append(a, n)
			}
			return a, nil
		}
		var kind string
		var m []string
		switch {
		case offlineLine.MatchString(line):
			kind = "line"
			m = offlineLine.FindStringSubmatch(line)
		case offlineRect.MatchString(line):
			kind = "rectangle"
			m = offlineRect.FindStringSubmatch(line)
		case offlineRectSize.MatchString(line):
			kind = "rectangle-size"
			m = offlineRectSize.FindStringSubmatch(line)
		case offlineCircle.MatchString(line):
			kind = "circle"
			m = offlineCircle.FindStringSubmatch(line)
		default:
			return nil, fmt.Errorf("Lệnh %d chưa hỗ trợ Offline. Dùng: Vẽ hình chữ nhật từ (0,0) đến (6000,8000); Vẽ đường tròn tâm (3000,4000) bán kính 500. Mỗi lệnh ngăn bằng dấu chấm phẩy hoặc xuống dòng; số theo đơn vị DWG.", len(shapes)+1)
		}
		a, e := vals(m)
		if e != nil {
			return nil, e
		}
		var shape M
		switch kind {
		case "line", "rectangle":
			shape = M{"kind": kind, "start": []any{a[0], a[1]}, "end": []any{a[2], a[3]}}
		case "rectangle-size":
			if a[0] <= 0 || a[1] <= 0 {
				return nil, errors.New("Chiều rộng và chiều dài phải lớn hơn 0.")
			}
			x, y := a[2], a[3]
			shape = M{"kind": "rectangle", "start": []any{x, y}, "end": []any{x + a[0], y + a[1]}}
		case "circle":
			shape = M{"kind": "circle", "center": []any{a[0], a[1]}, "radius": a[2]}
		}
		shapes = append(shapes, shape)
	}
	if e := validate("cad_draw", M{"drawing": "validation.dwg", "shapes": shapes}); e != nil {
		return nil, fmt.Errorf("Kế hoạch Offline không hợp lệ: %w", e)
	}
	return M{"shapes": shapes}, nil
}
