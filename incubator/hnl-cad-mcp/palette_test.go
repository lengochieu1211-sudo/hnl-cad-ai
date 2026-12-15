package main

import (
	"bytes"
	"context"
	"encoding/json"
	"encoding/xml"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestGeminiNativePlan(t *testing.T) {
	s := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path != "/models/gemini-test:generateContent" || r.Header.Get("x-goog-api-key") != "test-key" || r.Header.Get("Authorization") != "" {
			t.Error("bad endpoint/auth")
		}
		var x M
		if json.NewDecoder(r.Body).Decode(&x) != nil || x["contents"] == nil || x["systemInstruction"] == nil || x["generationConfig"].(map[string]any)["responseMimeType"] != "application/json" {
			t.Error("bad request")
		}
		json.NewEncoder(w).Encode(M{"candidates": []M{{"content": M{"parts": []M{{"text": "internal thought", "thought": true}, {"text": planJSON}}}}}})
	}))
	defer s.Close()
	p, e := aiPlan(context.Background(), s.Client(), provider{s.URL + "/models/", "gemini"}, AIInput{Model: "models/gemini-test", Key: "test-key", Prompt: "Vẽ hình chữ nhật"}, 4)
	if e != nil || len(p["shapes"].([]any)) != 2 {
		t.Fatalf("%v %v", p, e)
	}
}
func TestGeminiModelDiscovery(t *testing.T) {
	calls := 0
	s := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		calls++
		if r.Header.Get("x-goog-api-key") != "secret-test" || r.URL.Query().Get("key") != "" {
			t.Error("bad auth")
		}
		if r.URL.Query().Get("pageToken") == "next" {
			w.Write([]byte(`{"models":[{"name":"models/gemini-b","supportedGenerationMethods":["generateContent"]},{"name":"models/gemini-a","supportedGenerationMethods":["generateContent"]}]}`))
			return
		}
		w.Write([]byte(`{"models":[{"name":"models/gemini-a","supportedGenerationMethods":["generateContent"]},{"name":"models/embed","supportedGenerationMethods":["embedContent"]}],"nextPageToken":"next"}`))
	}))
	defer s.Close()
	ids, e := listModels(context.Background(), s.Client(), modelSpec{s.URL, "gemini"}, "secret-test")
	if e != nil || strings.Join(ids, ",") != "gemini-a,gemini-b" || calls != 2 {
		t.Fatalf("%v %v %d", ids, e, calls)
	}
}
func TestOtherModelDiscovery(t *testing.T) {
	for _, x := range []struct{ kind, body, want string }{{"compatible", `{"data":[{"id":"model-x"}]}`, "model-x"}, {"claude", `{"data":[{"id":"claude-test"}],"has_more":false}`, "claude-test"}, {"ollama", `{"models":[{"name":"local:3b"}]}`, "local:3b"}} {
		t.Run(x.kind, func(t *testing.T) {
			s := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				if x.kind == "claude" && r.Header.Get("x-api-key") != "key" {
					t.Error("auth")
				}
				if x.kind == "compatible" && r.Header.Get("Authorization") != "Bearer key" {
					t.Error("auth")
				}
				if x.kind == "ollama" && r.Header.Get("Authorization") != "" {
					t.Error("unexpected auth")
				}
				w.Write([]byte(x.body))
			}))
			defer s.Close()
			ids, e := listModels(context.Background(), s.Client(), modelSpec{s.URL, x.kind}, "key")
			if e != nil || strings.Join(ids, ",") != x.want {
				t.Fatalf("%v %v", ids, e)
			}
		})
	}
}
func TestAPIErrorDoesNotLeak(t *testing.T) {
	e := apiError(400, []byte(`{"error":{"status":"INVALID_ARGUMENT","message":"secret-key-leak"}}`))
	if strings.Contains(e.Error(), "secret-key-leak") || !strings.Contains(e.Error(), "400") {
		t.Fatal(e)
	}
}
func TestPaletteDemoProtocol(t *testing.T) {
	var b bytes.Buffer
	if e := paletteCLI(strings.NewReader(`{"Action":"plan","Provider":"Demo","Units":4}`), &b); e != nil {
		t.Fatal(e)
	}
	var x M
	if e := json.Unmarshal(b.Bytes(), &x); e != nil || x["ok"] != true || len(x["result"].(map[string]any)["shapes"].([]any)) != 2 {
		t.Fatal(b.String())
	}
}
func TestPaletteManifest(t *testing.T) {
	app := t.TempDir()
	var log bytes.Buffer
	if e := installPalettes(app, map[string][]byte{"2023": []byte("test fixture")}, &log); e != nil {
		t.Fatal(e)
	}
	root := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle")
	raw, e := os.ReadFile(filepath.Join(root, "PackageContents.xml"))
	if e != nil {
		t.Fatal(e)
	}
	if !strings.Contains(string(raw), `LoadOnAutoCADStartup="False" LoadOnCommandInvocation="True"`) || !strings.Contains(string(raw), `Global="HNLCADAI" Local="HNLCADAI"`) || !strings.Contains(string(raw), `Global="HNLAI" Local="HNLAI"`) {
		t.Fatal("Native palette must demand-load only on its own commands")
	}
	var p struct {
		Components []struct {
			Requirements struct {
				Min string `xml:"SeriesMin,attr"`
				Max string `xml:"SeriesMax,attr"`
			} `xml:"RuntimeRequirements"`
			Entry struct {
				Module string `xml:"ModuleName,attr"`
			} `xml:"ComponentEntry"`
		} `xml:"Components"`
	}
	if e = xml.Unmarshal(raw, &p); e != nil || len(p.Components) != 2 || p.Components[1].Requirements.Min != "R24.2" || p.Components[1].Requirements.Max != "R24.2" {
		t.Fatalf("bad manifest %+v %v", p, e)
	}
	if e = verifyBytes(filepath.Join(root, "Contents", "2023", "Hnl.CadMcp.Palette.dll"), []byte("test fixture")); e != nil {
		t.Fatal(e)
	}
}

func TestProbeGeometry(t *testing.T) {
	good := M{"shapes": []any{M{"kind": "line", "start": []any{0., 0.}, "end": []any{100., 0.}}}}
	if r, e := verifyProbe(good); e != nil || r["verified"] != true {
		t.Fatalf("%v %v", r, e)
	}
	for _, p := range []M{
		{"message": "clarification"},
		{"shapes": []any{M{"kind": "circle", "center": []any{0., 0.}, "radius": 100.}}},
		{"shapes": []any{M{"kind": "line", "start": []any{0., 0.}, "end": []any{99., 0.}}}},
		{"shapes": []any{M{"kind": "line", "start": []any{0., 0.}, "end": []any{100., 0.}}, M{"kind": "line"}}},
	} {
		if _, e := verifyProbe(p); e == nil {
			t.Fatalf("incorrect probe accepted: %v", p)
		}
	}
}
func TestPaletteWorkerVersionAndDemoProbe(t *testing.T) {
	var b bytes.Buffer
	if e := paletteCLI(strings.NewReader(`{"Action":"probe","Provider":"Demo"}`), &b); e != nil {
		t.Fatal(e)
	}
	var r M
	if e := json.Unmarshal(b.Bytes(), &r); e != nil || r["ok"] != false || r["version"] != version {
		t.Fatal(b.String())
	}
}
func TestPaletteDrawReceiptContract(t *testing.T) {
	s := string(paletteSource)
	for _, v := range []string{"ent.Handle.ToString()", "tr.Commit();committed=true", "FitNewObjects(doc,extents.Value)", "doc.SendStringToExecute(\"HNLCADAPPLY \"", "CommandMethod(\"HNLCADAPPLY\",CommandFlags.Modal)", "verify.GetObject(id,OpenMode.ForRead)", "CommandMethod(\"HNLCADTEST\",CommandFlags.Modal)", `probe=Button("Thử AI",false)`, "0.4.6-test"} {
		if !strings.Contains(s, v) {
			t.Fatalf("missing source contract: %s", v)
		}
	}
	if strings.Index(s, "tr.Commit();committed=true") > strings.Index(s, "FitNewObjects(doc,extents.Value)") {
		t.Fatal("zoom must happen after commit")
	}
}

func TestStagePaletteKeepsExistingManifest(t *testing.T) {
	app := t.TempDir()
	var log bytes.Buffer
	path := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle", "PackageContents.xml")
	old := []byte("old manifest fixture")
	if e := put(path, old); e != nil {
		t.Fatal(e)
	}
	if _, e := stagePalettes(app, nil, &log); e == nil {
		t.Fatal("accepted empty DLL set")
	}
	if e := verifyBytes(path, old); e != nil {
		t.Fatal(e)
	}
	final, e := stagePalettes(app, map[string][]byte{"2023": []byte("fixture DLL")}, &log)
	if e != nil || !strings.Contains(string(final), "Hnl.CadMcp.Palette.dll") {
		t.Fatalf("%s %v", final, e)
	}
	if e := verifyBytes(path, old); e != nil {
		t.Fatal(e)
	}
}

func TestModelPaginationRejectsIncomplete(t *testing.T) {
	for _, tc := range []struct{ kind, body string }{{"gemini", `{"models":[{"name":"models/a","supportedGenerationMethods":["generateContent"]}],"nextPageToken":"same"}`}, {"claude", `{"data":[{"id":"claude-a"}],"has_more":true}`}} {
		t.Run(tc.kind, func(t *testing.T) {
			s := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) { w.Write([]byte(tc.body)) }))
			defer s.Close()
			ids, e := listModels(context.Background(), s.Client(), modelSpec{s.URL, tc.kind}, "key")
			if e == nil || ids != nil {
				t.Fatal(ids, e)
			}
		})
	}
}

func TestPaletteUTF8Preamble(t *testing.T) {
	var b bytes.Buffer
	req := "\ufeff" + `{"Action":"plan","Provider":"Demo","Units":4,"Prompt":"Vẽ hình chữ nhật"}`
	if e := paletteCLI(strings.NewReader(req), &b); e != nil {
		t.Fatal(e)
	}
	var x M
	if e := json.Unmarshal(b.Bytes(), &x); e != nil || x["ok"] != true {
		t.Fatal(b.String())
	}
}

func TestGeminiTextModelFiltering(t *testing.T) {
	s := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Write([]byte(`{"models":[{"name":"models/gemini-test-flash","supportedGenerationMethods":["generateContent"]},{"name":"models/gemini-test-flash-image","supportedGenerationMethods":["generateContent"]},{"name":"models/gemini-test-tts","supportedGenerationMethods":["generateContent"]},{"name":"models/gemini-robotics","supportedGenerationMethods":["generateContent"]},{"name":"models/gemma-test","supportedGenerationMethods":["generateContent"]}]}`))
	}))
	defer s.Close()
	ids, e := listModels(context.Background(), s.Client(), modelSpec{s.URL, "gemini"}, "key")
	if e != nil || strings.Join(ids, ",") != "gemini-test-flash,gemma-test" {
		t.Fatalf("%v %v", ids, e)
	}
}
func TestGeminiKeyResolution(t *testing.T) {
	t.Setenv("GEMINI_API_KEY", "  ")
	t.Setenv("GOOGLE_API_KEY", ` "AQ.test" `)
	if providerKey("Gemini", "") != "AQ.test" || providerKey("Gemini", " 'explicit' ") != "explicit" {
		t.Fatal("fallback or explicit precedence")
	}
	t.Setenv("GEMINI_API_KEY", " gemini-test ")
	if providerKey("Gemini", "") != "gemini-test" {
		t.Fatal("environment priority")
	}
}
func TestGeminiListDiagnostics(t *testing.T) {
	s := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.WriteHeader(400)
		w.Write([]byte(`{"error":{"status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_SERVICE_BLOCKED"}],"message":"private-fixture"}}`))
	}))
	defer s.Close()
	_, e := listModels(context.Background(), s.Client(), modelSpec{s.URL, "gemini"}, "key")
	if e == nil || !strings.Contains(e.Error(), "Tải danh sách model") || !strings.Contains(e.Error(), "API_KEY_SERVICE_BLOCKED") || strings.Contains(e.Error(), "private-fixture") {
		t.Fatal(e)
	}
}

func TestModelCatalogWithoutKey(t *testing.T) {
	for _, name := range []string{"Gemini", "OpenAI", "Claude", "Grok", "DeepSeek"} {
		t.Run(name, func(t *testing.T) {
			ids, source, notice := discoverModels(context.Background(), nil, name, modelEndpoints[name], "")
			if len(ids) == 0 || source != "reference" || !strings.Contains(notice, "chưa xác thực") {
				t.Fatalf("%v %s %s", ids, source, notice)
			}
		})
	}
}
func TestModelCatalogFailedAuthAndLive(t *testing.T) {
	for _, status := range []int{401, 200} {
		t.Run(http.StatusText(status), func(t *testing.T) {
			s := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				if r.Header.Get("Authorization") != "Bearer test-key" {
					t.Error("wrong authorization")
				}
				w.WriteHeader(status)
				if status == 200 {
					w.Write([]byte(`{"data":[{"id":"account-model"}]}`))
				} else {
					w.Write([]byte(`{"error":{"message":"private-data"}}`))
				}
			}))
			defer s.Close()
			ids, source, notice := discoverModels(context.Background(), s.Client(), "OpenAI", modelSpec{s.URL, "compatible"}, "test-key")
			if status == 200 {
				if source != "api" || strings.Join(ids, ",") != "account-model" {
					t.Fatal(ids, source)
				}
			} else if source != "reference" || len(ids) == 0 || !strings.Contains(notice, "401") || strings.Contains(notice, "private-data") {
				t.Fatal(ids, source, notice)
			}
		})
	}
}
func TestPaletteModelCatalogContract(t *testing.T) {
	t.Setenv("GEMINI_API_KEY", "")
	t.Setenv("GOOGLE_API_KEY", "")
	var b bytes.Buffer
	if e := paletteCLI(strings.NewReader(`{"Action":"models","Provider":"Gemini"}`), &b); e != nil {
		t.Fatal(e)
	}
	var x M
	if e := json.Unmarshal(b.Bytes(), &x); e != nil || x["ok"] != true || x["model_source"] != "reference" || len(x["result"].([]any)) == 0 {
		t.Fatal(b.String())
	}
}

// UI source contract only; actual standalone rendering is tested on Windows.
func TestOfflineDefaultAndPreviewContract(t *testing.T) {
	s := string(paletteSource)
	for _, want := range []string{`provider.SelectedIndex=1`, `Text=OfflineExample`, `prompt.ReadOnly=b||provider.Text=="Demo"`, `picture.ClearPlan()`, `picture.SetPlan(data)`, `targetUnits!=(int)current.Database.Insunits`, `targetLayer!=current.Database.Clayer`, `HNL_STANDALONE_PREVIEW`} {
		if !strings.Contains(s, want) {
			t.Fatal("missing UI contract: ", want)
		}
	}
	if a, b := strings.Index(s, "picture.SetPlan(data)"), strings.Index(s, "pending=data;if(provider.Text!=\"Demo\")"); a < 0 || b < 0 || a > b {
		t.Fatal("invalid preview should not arm drawing")
	}
}

func TestNormalizeCopiedKeyEdges(t *testing.T) {
	for _, input := range []string{"\ufeffAQ.test\u200b", "  \"AQ.test\"  ", " \u200bAQ.test\ufeff "} {
		if normalizeKey(input) != "AQ.test" {
			t.Fatal("key edge normalization failed")
		}
	}
	if normalizeKey("AQ.a b") != "AQ.a b" {
		t.Fatal("interior characters must not be changed")
	}
}
func TestExpandedReferenceCatalog(t *testing.T) {
	for _, name := range []string{"Gemini", "OpenAI", "Claude", "Grok", "DeepSeek", "Ollama"} {
		seen := map[string]bool{}
		for _, id := range referenceModels[name] {
			if id == "" || seen[id] {
				t.Fatalf("%s invalid catalog", name)
			}
			seen[id] = true
		}
	}
	if len(referenceModels["OpenAI"]) < 8 || len(referenceModels["Gemini"]) < 6 {
		t.Fatal("catalog regression")
	}
}

func TestSeparateSettingsContract(t *testing.T) {
	s := string(paletteSource)
	for _, want := range []string{`settings=Button("Cài đặt",false)`, `Section(settingsRoot,"KẾT NỐI AI")`, `AcApp.ShowModalDialog(dialog)`, `shell.Controls.Remove(settingsRoot)`, `shell.Controls.Remove(closeSettings)`, `if(busy){e.Cancel=true;return;}`, `settings.Enabled=!b`, `closeSettings.Enabled=!b`} {
		if !strings.Contains(s, want) {
			t.Fatal("missing settings contract: ", want)
		}
	}
	if strings.Contains(s, "new PictureBox") || strings.Contains(s, `Section(root,"AI")`) {
		t.Fatal("branding or AI settings in main work area")
	}
}

func TestDraftingPresentationContract(t *testing.T) {
	s := string(paletteSource)
	for _, want := range []string{"HNL-AI-GEOM", "HNL-AI-TEXT", "HNL-AI-DIM", "HNL-AI-FRAME", "new AlignedDimension", "ent.LineWeight=LineWeight.ByLayer", "if(layersOn&&!explicitLayer)", "queuedLayers=autoLayers.Checked", "DraftSummary(data)", "if(table.Has(name))id=table[name]"} {
		if !strings.Contains(s, want) {
			t.Fatal("missing drafting contract: ", want)
		}
	}
}

func TestSessionFeedAndModelSearchContract(t *testing.T) {
	s := string(paletteSource)
	for _, want := range []string{`root.Controls.Add(composer,0,3)`, `root.Controls.Add(work,0,1)`, `status.AppendEntry("Bạn",`, `ModelFilter.Match(allModels,term)`, `model.Text=selected`, `totalCost>FeedBudget||entries.Count>EntryLimit`, `entries.Dequeue().Cost`, `public new void Clear()`, `previewRoot.Visible=true`, `previewRoot.Visible=false`, `e.SuppressKeyPress=true`, `ReadOnly=true;DetectUrls=false`} {
		if !strings.Contains(s, want) {
			t.Fatal("missing session UI contract: ", want)
		}
	}
}

func TestHiddenTechnicalDocumentLabel(t *testing.T) {
	s := string(paletteSource)
	if strings.Contains(s, "root.Controls.Add(docLabel") || !strings.Contains(s, "Add(settingsRoot,docLabel)") || !strings.Contains(s, "targetUnits!=(int)current.Database.Insunits") {
		t.Fatal("DWG label must be settings only, with context checks intact")
	}
}

func TestPlanCancelAndElapsedContract(t *testing.T) {
	s := string(paletteSource)
	for _, want := range []string{"planCancellation.Cancel()", "planWatch.Elapsed.TotalSeconds", "token.ThrowIfCancellationRequested()", "WorkerPipe.Run(psi,data,limit,token)", "linked.Token.Register(()=>Stop(p))", "timeout.CancelAfter(limitMs)", "planCancellation.Dispose()", "Đã dừng yêu cầu. Chưa vẽ."} {
		if !strings.Contains(s, want) {
			t.Fatal("missing cancel contract: ", want)
		}
	}
}

func TestCompactPreviewContract(t *testing.T) {
	s := string(paletteSource)
	for _, want := range []string{`AutoSize=false,Height=35`, `previewRoot.Controls.Add(Pair(openPreview,draw),0,0)`, `openPreview.Click+=(x,e)=>OpenPreview()`, `AcApp.ShowModalDialog(dialog)`, `layout.Controls.Remove(picture);layout.Controls.Remove(preview)`, `queued=pending;pending=null;conversation.Clear();previewRoot.Visible=false`} {
		if !strings.Contains(s, want) {
			t.Fatal("missing compact preview contract: ", want)
		}
	}
	if strings.Contains(s, "work.ClientSize.Height-160") || strings.Contains(s, `Section(previewRoot,"XEM TRƯỚC")`) {
		t.Fatal("old expanding preview layout")
	}
}

func TestOfflineProposalMemoryUIContract(t *testing.T) {
	s := string(paletteSource)
	for _, want := range []string{`if(provider.Text!="Demo")input["History"]=conversation.Snapshot()`, `if(provider.Text!="HNL Offline"||!IsOfflineProceed(requestText))`, `if(provider.Text=="HNL Offline")conversation.Clear();conversation.Add(requestText`, `if(provider.Text=="HNL Offline")conversation.Clear();Say("Đã dừng yêu cầu. Chưa vẽ.")`, `queued=pending;pending=null;conversation.Clear()`} {
		if !strings.Contains(s, want) { t.Fatal("missing offline proposal boundary: ", want) }
	}
}
