package main

// Higher-level geometry for native Palette only. External MCP and legacy Lisp
// continue using their original allowlist and wire protocol.
import (
	"errors"
	"fmt"
	"math"
	"regexp"
	"strconv"
	"strings"
)

func nativeShapesSchema() M {
	base := toolsList()[2]["inputSchema"].(M)["properties"].(M)["shapes"].(M)
	variants := append([]M(nil), base["items"].(M)["oneOf"].([]M)...)
	p := pointSchema()
	n := schema("number")
	positive := M{"type": "number", "exclusiveMinimum": 0}
	variants = append(variants,
		shape("arc", M{"center": p, "radius": positive, "start_angle": n, "sweep": positive}, "center", "radius", "start_angle", "sweep"),
		shape("wall", M{"start": p, "end": p, "thickness": positive}, "start", "end", "thickness"),
		shape("door", M{"hinge": p, "width": positive, "closed_angle": n, "opening": n}, "hinge", "width", "closed_angle", "opening"))
	return M{"type": "array", "minItems": 1, "maxItems": 100, "items": M{"oneOf": variants}}
}
func xy(x, y float64) []any { return []any{x, y} }
func angleNorm(a float64) float64 {
	a = math.Mod(a, 360)
	if a < 0 {
		a += 360
	}
	return a
}
func ray(p [2]float64, r, a float64) []any {
	t := a * math.Pi / 180
	return xy(p[0]+r*math.Cos(t), p[1]+r*math.Sin(t))
}
func arcOK(s M) bool {
	p, b := point(s["center"])
	r, c := num(s["radius"])
	a, d := num(s["start_angle"])
	w, e := num(s["sweep"])
	return b && c && d && e && r > 0 && a >= 0 && a < 360 && w > 0 && w < 360 && math.Abs(p[0])+r <= 1e9 && math.Abs(p[1])+r <= 1e9 && only(s, "kind", "center", "radius", "start_angle", "sweep")
}
func expandNativePlan(plan M) (M, error) {
	raw, ok := plan["shapes"].([]any)
	if !ok || len(raw) < 1 || len(raw) > 100 {
		return nil, errors.New("Expected 1–100 shapes")
	}
	if l, exists := plan["layer"]; exists && !str(l, 255) {
		return nil, errors.New("Invalid layer")
	}
	out := make([]any, 0, len(raw))
	for i, item := range raw {
		s, ok := item.(M)
		if !ok {
			return nil, fmt.Errorf("Hình %d không hợp lệ", i+1)
		}
		var produced []M
		role := ""
		switch s["kind"] {
		case "wall":
			a, b := point(s["start"])
			z, c := point(s["end"])
			t, d := num(s["thickness"])
			if !b || !c || !d || t <= 0 || a == z || !only(s, "kind", "start", "end", "thickness") {
				return nil, fmt.Errorf("Tường %d không hợp lệ", i+1)
			}
			dx, dy := z[0]-a[0], z[1]-a[1]
			length := math.Hypot(dx, dy)
			nx, ny := -dy/length*t/2, dx/length*t/2
			produced = []M{{"kind": "polyline", "points": []any{xy(a[0]+nx, a[1]+ny), xy(z[0]+nx, z[1]+ny), xy(z[0]-nx, z[1]-ny), xy(a[0]-nx, a[1]-ny)}, "closed": true}}
			role = "wall"
		case "door":
			h, b := point(s["hinge"])
			w, c := num(s["width"])
			a, d := num(s["closed_angle"])
			o, e := num(s["opening"])
			if !b || !c || !d || !e || w <= 0 || a < 0 || a >= 360 || o == 0 || math.Abs(o) > 180 || !only(s, "kind", "hinge", "width", "closed_angle", "opening") {
				return nil, fmt.Errorf("Cửa %d không hợp lệ", i+1)
			}
			start := a
			if o < 0 {
				start = a + o
			}
			produced = []M{{"kind": "line", "start": xy(h[0], h[1]), "end": ray(h, w, a+o)}, {"kind": "arc", "center": xy(h[0], h[1]), "radius": w, "start_angle": angleNorm(start), "sweep": math.Abs(o)}}
			role = "door"
		default:
			produced = []M{s}
		}
		for _, v := range produced {
			if v["kind"] == "arc" {
				if !arcOK(v) {
					return nil, fmt.Errorf("Cung %d không hợp lệ", i+1)
				}
			} else if err := validate("cad_draw", M{"drawing": "validation.dwg", "shapes": []any{v}}); err != nil {
				return nil, fmt.Errorf("Hình %d không hợp lệ: %w", i+1, err)
			}
			if role != "" {
				v["role"] = role
			}
			out = append(out, v)
			if len(out) > 100 {
				return nil, errors.New("Sau khai triển vượt 100 đối tượng; hãy chia thành nhiều phần.")
			}
		}
	}
	result := M{"shapes": out}
	if l, exists := plan["layer"]; exists {
		result["layer"] = l
	}
	return result, nil
}

var wallRule = regexp.MustCompile(`^(?:vẽ\s+)?tường\s+từ\s*` + offlinePoint + `\s+đến\s*` + offlinePoint + `\s+dày\s*` + offlineNum + `$`)
var doorRule = regexp.MustCompile(`^(?:vẽ\s+)?cửa\s+bản lề\s*` + offlinePoint + `\s+rộng\s*` + offlineNum + `\s+góc\s*` + offlineNum + `\s+mở\s*` + offlineNum + `$`)
var arcRule = regexp.MustCompile(`^(?:vẽ\s+)?cung tròn\s+tâm\s*` + offlinePoint + `\s+bán kính\s*` + offlineNum + `\s+góc\s*` + offlineNum + `\s+quét\s*` + offlineNum + `$`)

func nativeOfflinePlan(prompt string) (M, error) {
	if len(prompt) > 12000 || strings.ContainsRune(prompt, 0) {
		return nil, errors.New("Câu lệnh không hợp lệ")
	}
	var shapes []any
	for _, raw := range offlineSplit.Split(prompt, -1) {
		line := strings.Join(strings.Fields(strings.ToLower(raw)), " ")
		if line == "" {
			continue
		}
		var m []string
		kind := ""
		for _, rule := range []struct {
			re *regexp.Regexp
			k  string
		}{{wallRule, "wall"}, {doorRule, "door"}, {arcRule, "arc"}} {
			if match := rule.re.FindStringSubmatch(line); match != nil {
				m = match
				kind = rule.k
				break
			}
		}
		if m == nil {
			p, e := offlinePlan(line)
			if e != nil {
				return nil, fmt.Errorf("%w | Ví dụ: Vẽ tường từ (0,0) đến (6000,0) dày 200; Vẽ cửa bản lề (1000,0) rộng 900 góc 0 mở 90", e)
			}
			shapes = append(shapes, p["shapes"].([]any)...)
			continue
		}
		a := make([]float64, len(m)-1)
		for i, v := range m[1:] {
			n, e := strconv.ParseFloat(v, 64)
			if e != nil {
				return nil, errors.New("Số không hợp lệ")
			}
			if _, ok := num(n); !ok {
				return nil, errors.New("Số vượt phạm vi")
			}
			a[i] = n
		}
		switch kind {
		case "wall":
			shapes = append(shapes, M{"kind": kind, "start": xy(a[0], a[1]), "end": xy(a[2], a[3]), "thickness": a[4]})
		case "door":
			shapes = append(shapes, M{"kind": kind, "hinge": xy(a[0], a[1]), "width": a[2], "closed_angle": a[3], "opening": a[4]})
		case "arc":
			shapes = append(shapes, M{"kind": kind, "center": xy(a[0], a[1]), "radius": a[2], "start_angle": a[3], "sweep": a[4]})
		}
	}
	return expandNativePlan(M{"shapes": shapes})
}
