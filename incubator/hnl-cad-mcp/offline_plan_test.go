package main

import (
	"bytes"
	"context"
	"encoding/json"
	"strings"
	"testing"
)

func TestOfflineVietnameseGeometry(t *testing.T) {
	p, e := offlinePlan("Vẽ hình chữ nhật 6000 × 8000 từ (-100,200); Vẽ đường tròn tâm (2900,4200), bán kính 500\nVẽ đường thẳng từ (-1.5,2) đến (3,4)")
	if e != nil {
		t.Fatal(e)
	}
	a := p["shapes"].([]any)
	if len(a) != 3 {
		t.Fatal(a)
	}
	end, _ := point(a[0].(M)["end"])
	if end != [2]float64{5900, 8200} {
		t.Fatal(end)
	}
	if a[1].(M)["radius"] != 500.0 || a[2].(M)["kind"] != "line" {
		t.Fatal(a)
	}
}
func TestOfflineRejectsUnsafeOrAmbiguous(t *testing.T) {
	for _, p := range []string{"", "vẽ phòng 6000 x 8000", "vẽ đường tròn tâm (0,0) bán kính -1", "vẽ hình chữ nhật từ (0,0) đến (0,1)", "vẽ hình chữ nhật -1 x 2 từ (0,0)", "vẽ hình chữ nhật 1000 x 2 từ (999999999,0)", "vẽ đường thẳng từ (0,0) đến (0,0)", "vẽ đường tròn tâm (0,0) bán kính 1m", "vẽ đường thẳng từ (0,0) đến (1,1); xóa tất cả", "vẽ đường tròn tâm (0,0) bán kính 500, rồi lưu", strings.Repeat("vẽ đường tròn tâm (0,0) bán kính 1;", 101)} {
		if plan, e := offlinePlan(p); e == nil || plan != nil {
			t.Errorf("accepted unsupported command %q", p)
		}
	}
}
func TestOfflineCADProtocol(t *testing.T) {
	p, e := cadGenerate(context.Background(), AIInput{Provider: "HNL Offline", Prompt: "Vẽ hình chữ nhật từ (0,0) đến (12,34)"}, 4)
	if e != nil {
		t.Fatal(e)
	}
	s, e := encodeCADPlan(p)
	if e != nil || !strings.Contains(s, "rectangle\n0\n0\n12\n34\n") {
		t.Fatal(s, e)
	}
	var b bytes.Buffer
	if e = paletteCLI(strings.NewReader(`{"Action":"plan","Provider":"HNL Offline","Units":4,"Prompt":"Vẽ đường tròn tâm (2,3) bán kính 7"}`), &b); e != nil {
		t.Fatal(e)
	}
	var r M
	if e = json.Unmarshal(b.Bytes(), &r); e != nil || r["ok"] != true {
		t.Fatal(b.String())
	}
	a := r["result"].(M)["shapes"].([]any)
	if len(a) != 1 || a[0].(M)["radius"] != 7.0 {
		t.Fatal(a)
	}
}
