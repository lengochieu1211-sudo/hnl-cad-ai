package main

import (
	"fmt"
	"regexp"
	"strconv"
	"strings"
)

// An intentionally narrow, parametric schematic: not a general architectural solver.
// Exact full-match grammar avoids silently ignoring additional design constraints.
var houseShort = regexp.MustCompile(`^(?:(vẽ|hãy vẽ|mẫu) )?mặt bằng nhà cấp 4(?: kích thước)? ([0-9]+(?:[.,][0-9]+)?)\s*[x×]\s*([0-9]+(?:[.,][0-9]+)?)\s*(mm|m)(?:, 2 phòng ngủ, 1 phòng khách, 1 bếp, 1 vệ sinh, tường ([0-9]+)\s*mm)?package main

import (
	"fmt"
	"regexp"
	"strconv"
	"strings"
)

// An intentionally narrow, parametric schematic: not a general architectural solver.
// Exact full-match grammar avoids silently ignoring additional design constraints.
)
var houseFull = regexp.MustCompile(`^(?:vẽ )?mặt bằng nhà cấp 4 kích thước ([0-9]+(?:\.[0-9]+)?)\s*[x×]\s*([0-9]+(?:\.[0-9]+)?)\s*m \(tính theo đơn vị mm là ([0-9]+)\s*[x×]\s*([0-9]+)\), gồm 2 phòng ngủ, phòng khách,\s*1 bếp, 1 vệ sinh\? 3\. chiều dày tường, tường ([0-9]+)\s*mm, không yêu cầu vị trí cửa chính, cửa sổ hoặc kích thước cụ thể cho từng phòng\s*, thiết kế sơ bộ sơ đồ công năng(?:,\s*\.\s*đơn vị bản vẽ sử dụng là milimét \(mm\))?$`)

// A limited explicit go-ahead, not a general natural-language parser.
func houseProceed(prompt string) bool {
	switch strings.Trim(strings.Join(strings.Fields(strings.ToLower(prompt)), " "), " .!") {
	case "cứ vẽ đi", "cứ vẽ", "vẽ đi", "tự bố trí giúp", "tự đề xuất", "thiết kế sơ bộ":
		return true
	}
	return false
}

func houseProposal(prompt string, units int, fresh bool) (M, bool, error) {
	if len(prompt) > 12000 || strings.ContainsRune(prompt, 0) {
		return nil, false, nil
	}
	s := strings.TrimRight(strings.Join(strings.Fields(strings.ToLower(prompt)), " "), " .!")
	var w, l, t float64
	t = 100
	parse := func(v string) float64 { n, _ := strconv.ParseFloat(strings.ReplaceAll(v, ",", "."), 64); return n }
	if a := houseShort.FindStringSubmatch(s); a != nil {
		if !fresh && a[1] != "mẫu" {
			return nil, false, nil
		}
		scale := 1000.0
		if a[4] == "mm" { scale = 1 }
		w, l = parse(a[2])*scale, parse(a[3])*scale
		if a[5] != "" {
			t = parse(a[5])
		}
	} else if a := houseFull.FindStringSubmatch(s); a != nil && fresh {
		w, l, t = parse(a[1])*1000, parse(a[2])*1000, parse(a[5])
		if w != parse(a[3]) || l != parse(a[4]) {
			return nil, false, nil
		}
	} else {
		return nil, false, nil
	}
	// Supported proportions only; defer other requests to the general planner.
	if w < 4800 || w > 6500 || l < 14000 || l > 19000 || t < 100 || t > 200 {
		return nil, false, nil
	}
	if units != 4 {
		return M{"message": "Mẫu sơ bộ này dùng mm. Hãy đặt INSUNITS=4 trong DWG hoặc dùng bản vẽ mm rồi lập lại kế hoạch. HNL không tự đổi đơn vị."}, true, nil
	}
	var shapes []any
	wall := func(x1, y1, x2, y2 float64, openings ...M) {
		m := M{"kind": "wall", "start": xy(x1, y1), "end": xy(x2, y2), "thickness": t}
		if len(openings) > 0 {
			g := make([]any, len(openings))
			for i, o := range openings {
				g[i] = o
			}
			m["openings"] = g
		}
		shapes = append(shapes, m)
	}
	door := func(offset, width, angle float64) M {
		return M{"offset": offset, "width": width, "hinge": "start", "opening": angle}
	}
	text := func(name string, x, y float64) {
		shapes = append(shapes, M{"kind": "text", "position": xy(x, y), "height": 180.0, "text": name})
	}
	// Exterior dimensions are exactly w × l, WCS origin front-left.
	wall(0, t/2, w, t/2, door(w/2-550, 1100, 90))
	wall(0, l-t/2, w, l-t/2)
	wall(t/2, t, t/2, l-t)
	wall(w-t/2, t, w-t/2, l-t)
	// Four longitudinal zones. Clear passage 1000 mm, bedrooms access from passage.
	clear := l - 5*t
	living, bed := clear*.25, clear*.22
	y1 := t + living + t/2
	y2 := y1 + t + bed
	y3 := y2 + t + bed
	xpart := w - t - 1000 - t/2
	for _, y := range []float64{y1, y2, y3} {
		wall(t, y, xpart-t/2, y)
	}
	start := y1 - t/2
	wall(xpart, start, xpart, y3+t/2, door(t+500, 900, 90), door(y2+t/2+500-start, 900, 90))
	// Rear WC 1500 × 1800 clear, opening to kitchen.
	xwc, ywc := w-t-1500-t/2, l-t-1800-t/2
	wall(xwc-t/2, ywc, w-t, ywc, door(350, 800, 90))
	wall(xwc, ywc+t/2, xwc, l-t)
	text("PHÒNG KHÁCH", t+350, t+living/2)
	text("PHÒNG NGỦ 1", t+350, y1+t/2+bed/2)
	text("PHÒNG NGỦ 2", t+350, y2+t/2+bed/2)
	text("BẾP + ĂN", t+350, y3+t/2+1000)
	text("WC", xwc+t/2+250, ywc+t/2+800)
    libraryUsed:=libraryAvailable()
    if libraryUsed{shapes=append(shapes,houseWCFixtures(xwc+t/2,w-t,l-t)...)}
	result, err := expandNativePlan(M{"shapes": shapes})
	if err != nil {
		return nil, true, err
	}
	result["summary"] = fmt.Sprintf("Mẫu sơ bộ HNL cục bộ (không gọi AI): %.0f × %.0f mm, tường %.0f mm; khách phía trước, 2 phòng ngủ giữa nhà, hành lang bên phải rộng 1000 mm, bếp và WC phía sau. Cửa chính giả định phía cạnh y=0; gốc WCS (0,0). Chưa bố trí cửa sổ, nội thất, DIM tổng thể, thông gió hay kết cấu; cần kiểm tra điều kiện thực tế trước khi triển khai. Xem trước rồi xác nhận.", w, l, t)
	if libraryUsed{result["summary"]=result["summary"].(string)+" Bố trí sơ bộ WC bằng 2 block mẫu bồn cầu/lavabo từ thư viện riêng; chưa kiểm tra tiêu chuẩn tiếp cận, cấp thoát nước hoặc sử dụng thực tế."}
 return result, true, nil
}
