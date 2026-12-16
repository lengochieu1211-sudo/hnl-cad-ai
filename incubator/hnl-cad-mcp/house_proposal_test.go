package main

import (
	"bytes"
	"context"
	"encoding/json"
	"math"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
)

func TestHouseProposalGeometry(t *testing.T) {
	for _, tc := range []struct {
		prompt  string
		w, l, t float64
	}{
		{"vẽ mặt bằng nhà cấp 4 5x15m", 5000, 15000, 100},
		{"vẽ mặt bằng nhà cấp 4 5000x15000mm", 5000, 15000, 100},
		{"mẫu mặt bằng nhà cấp 4 4,8 x 14,5 m, 2 phòng ngủ, 1 phòng khách, 1 bếp, 1 vệ sinh, tường 150mm", 4800, 14500, 150},
		{"mẫu mặt bằng nhà cấp 4 4.8x14m, 2 phòng ngủ, 1 phòng khách, 1 bếp, 1 vệ sinh, tường 200mm", 4800, 14000, 200},
		{"mẫu mặt bằng nhà cấp 4 6.5x19m", 6500, 19000, 100},
		{"mặt bằng nhà cấp 4 kích thước 5x15m (tính theo đơn vị mm là 5000x15000),  gồm 2 phòng ngủ, phòng khách,1 bếp, 1 vệ sinh? 3. Chiều dày tường, tường 100mm, không yêu cầu vị trí cửa chính, cửa sổ hoặc kích thước cụ thể cho từng phòng , thiết kế sơ bộ sơ đồ công năng, . Đơn vị bản vẽ sử dụng là milimét (mm)", 5000, 15000, 100},
	} {
		t.Run(tc.prompt, func(t *testing.T) {
			p, matched, e := houseProposal(tc.prompt, 4, true)
			if !matched || e != nil {
				t.Fatal(matched, e)
			}
			s := p["shapes"].([]any)
			if len(s) < 20 || len(s) > 100 || !strings.Contains(p["summary"].(string), "không gọi AI") {
				t.Fatal(p)
			}
			count := map[string]int{}
			minx, miny, maxx, maxy := math.Inf(1), math.Inf(1), math.Inf(-1), math.Inf(-1)
			check := func(a any) {
				q, ok := point(a)
				if !ok || q[0] < -1e-7 || q[1] < -1e-7 || q[0] > tc.w+1e-7 || q[1] > tc.l+1e-7 {
					t.Fatal("out of bounds", a)
				}
				minx = math.Min(minx, q[0])
				miny = math.Min(miny, q[1])
				maxx = math.Max(maxx, q[0])
				maxy = math.Max(maxy, q[1])
			}
			for _, v := range s {
				m := v.(M)
				k := m["kind"].(string)
				count[k]++
				switch k {
				case "polyline":
					for _, q := range m["points"].([]any) {
						check(q)
					}
				case "line":
					check(m["start"])
					check(m["end"])
				case "arc":
					check(m["center"])
				case "text":
					check(m["position"])
				}
			}
			if count["text"] != 5 || count["arc"] != 4 || count["line"] != 4 || math.Abs(minx) > 1e-7 || math.Abs(miny) > 1e-7 || math.Abs(maxx-tc.w) > 1e-7 || math.Abs(maxy-tc.l) > 1e-7 {
				t.Fatal(count, minx, miny, maxx, maxy)
			}
		})
	}
}
func TestHouseProposalNoSilentOverride(t *testing.T) {
	for _, q := range []string{"vẽ mặt bằng nhà cấp 4 5x15m, 3 phòng ngủ", "vẽ mặt bằng nhà cấp 4 5x15m; vẽ thêm bể", "vẽ mặt bằng nhà cấp 4 2x3m"} {
		if _, ok, _ := houseProposal(q, 4, true); ok {
			t.Fatal(q)
		}
	}
	if _, ok, _ := houseProposal("vẽ mặt bằng nhà cấp 4 5x15m", 4, false); ok {
		t.Fatal("history overridden")
	}
	p, ok, e := houseProposal("mẫu mặt bằng nhà cấp 4 5x15m", 6, false)
	if !ok || e != nil || p["message"] == nil || p["shapes"] != nil {
		t.Fatal(p, ok, e)
	}
	p, e = cadGenerate(context.Background(), AIInput{Provider: "Gemini", NativePalette: true, Prompt: "vẽ mặt bằng nhà cấp 4 5x15m"}, 4)
	if e != nil || p["shapes"] == nil {
		t.Fatal(p, e)
	}
}
func TestNativeProactiveSummary(t *testing.T) {
	p := plannerPrompt(4, true)
	if !strings.Contains(p, "DEFAULT TO A PROPOSAL") || !strings.Contains(p, "cứ vẽ đi") || !strings.Contains(p, `"summary"`) {
		t.Fatal(p)
	}
	if strings.Contains(plannerPrompt(4), "DEFAULT TO A PROPOSAL") {
		t.Fatal("legacy changed")
	}
	m := M{"shapes": []any{M{"kind": "circle", "center": xy(0, 0), "radius": 5.0}}, "summary": "Phác thảo test-secret"}
	result, e := normalizeAIPlan(m, "test-secret", true)
	if e != nil || result["summary"] != "Phác thảo [ẩn key]" {
		t.Fatal(result, e)
	}
	if _, e = normalizeAIPlan(M{"shapes": []any{M{"kind": "circle", "center": xy(0, 0), "radius": 0.0}}, "summary": "ok"}, "", true); e == nil {
		t.Fatal("summary bypass")
	}
}

func TestHouseProposalDelegationAndPaletteWire(t *testing.T) {
	input := AIInput{Provider: "Gemini", NativePalette: true, Prompt: "cứ vẽ đi", History: []ChatTurn{{"vẽ mặt bằng nhà cấp 4 5x15m", "Cần kích thước từng phòng?"}}}
	p, e := cadGenerate(context.Background(), input, 4)
	if e != nil || p["shapes"] == nil {
		t.Fatal(p, e)
	}
	var b bytes.Buffer
	if e := paletteCLI(strings.NewReader(`{"Action":"plan","Provider":"HNL Offline","Units":4,"Prompt":"vẽ mặt bằng nhà cấp 4 5x15m"}`), &b); e != nil {
		t.Fatal(e)
	}
	var result M
	if e := json.Unmarshal(b.Bytes(), &result); e != nil || result["ok"] != true {
		t.Fatal(b.String(), e)
	}
	plan := result["result"].(map[string]any)
	if plan["summary"] == nil || plan["shapes"] == nil {
		t.Fatal(plan)
	}
	if p, e := cadGenerate(context.Background(), AIInput{Provider: "unsupported", NativePalette: true, Prompt: "vẽ mặt bằng nhà cấp 4 5x15m"}, 4); e == nil || p != nil {
		t.Fatal("unsupported provider bypass")
	}
}
func TestProactiveGeminiRequest(t *testing.T) {
	calls := 0
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		calls++
		var body M
		if e := json.NewDecoder(r.Body).Decode(&body); e != nil {
			t.Error(e)
		}
		wire, _ := json.Marshal(body)
		for _, x := range []string{"DEFAULT TO A PROPOSAL", "cứ vẽ đi", "return actual shapes", "2 phòng ngủ"} {
			if !strings.Contains(string(wire), x) {
				t.Errorf("missing %s", x)
			}
		}
		json.NewEncoder(w).Encode(M{"candidates": []M{{"content": M{"parts": []M{{"text": `{"shapes":[{"kind":"rectangle","start":[0,0],"end":[5000,15000]}],"summary":"Sơ bộ, giả định bố trí tự chọn"}`}}}}}})
	}))
	defer srv.Close()
	p, e := aiPlan(context.Background(), srv.Client(), provider{srv.URL + "/models/", "gemini"}, AIInput{Model: "test", Key: "test-key", NativePalette: true, History: []ChatTurn{{"Vẽ nhà 2 phòng ngủ", "Chọn thứ tự phòng?"}}, Prompt: "cứ vẽ đi"}, 4)
	if e != nil || calls != 1 || p["shapes"] == nil || p["summary"] == nil {
		t.Fatal(p, e, calls)
	}
}
func TestProposalSummaryUIContract(t *testing.T) {
	s := string(paletteSource)
	for _, x := range []string{`data.ContainsKey("summary")`, `if(summary.Length>0)Say(summary)`, `picture.SetPlan(data)`, `pending=data`} {
		if !strings.Contains(s, x) {
			t.Fatal(x)
		}
	}
}

func TestOfflineDelegationR21(t *testing.T) {
	for _, q := range []string{"vẽ mặt bằng nhà cấp 4 5x15m", "Hãy vẽ mặt bằng nhà cấp 4 5 x 15 m!", "Vẽ hình chữ nhật từ (0,0) đến (5000,15000)"} {
		in := AIInput{Provider: "HNL Offline", NativePalette: true, Prompt: q}
		p, e := cadGenerate(context.Background(), in, 4)
		if e != nil || p["shapes"] == nil { t.Fatal(q, p, e) }
		in.Prompt = "cứ vẽ đi"
		in.History = []ChatTurn{{q, "Kế hoạch đề xuất chưa vẽ: xem trước"}}
		p2, e := cadGenerate(context.Background(), in, 4)
		a, _ := json.Marshal(p)
		b, _ := json.Marshal(p2)
		if e != nil || !bytes.Equal(a,b) { t.Fatal(q, string(a), string(b), e) }
	}
	for _, history := range [][]ChatTurn{nil, {{"vẽ mặt bằng nhà cấp 4 5x15m", "Chưa có kế hoạch"}}, {{"cứ vẽ đi", "Kế hoạch đề xuất chưa vẽ: xem trước"}}} {
		p, e := cadGenerate(context.Background(), AIInput{Provider:"HNL Offline", NativePalette:true, Prompt:"cứ vẽ đi", History:history}, 4)
		if e != nil || p["message"] == nil || p["shapes"] != nil { t.Fatal(p,e) }
	}
	if _, e := cadGenerate(context.Background(), AIInput{Provider:"HNL Offline", NativePalette:true, Prompt:"cứ vẽ đi", History:[]ChatTurn{{"vẽ mặt bằng nhà cấp 4 5x15m", ""}}}, 4); e == nil { t.Fatal("invalid history accepted") }
	if _, ok, _ := houseProposal("Hãy vẽ mặt bằng nhà cấp 4 5 x 15 m, 3 phòng ngủ!", 4, true); ok { t.Fatal("constraint discarded") }
}

func TestHouseExplicitUnitsR101(t *testing.T) {
 for _,q:=range []string{"vẽ mặt bằng nhà cấp 4 5000x15000","vẽ mặt bằng nhà cấp 4 5m x 15m","vẽ mặt bằng nhà cấp 4 5000x15000mm, 3 phòng ngủ","vẽ mặt bằng nhà cấp 4 5,000x15,000mm","vẽ mặt bằng nhà cấp 4 5000x15000m"} {
  if _,ok,_:=houseProposal(q,4,true);ok{t.Fatal("ambiguous or unsupported request accepted",q)}
 }
 p,ok,e:=houseProposal("vẽ mặt bằng nhà cấp 4 5000x15000mm",6,true)
 if !ok||e!=nil||p["message"]==nil||p["shapes"]!=nil{t.Fatal("wrong drawing units accepted",p,e)}
}
