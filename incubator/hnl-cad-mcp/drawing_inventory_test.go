package main

import ("testing";"bytes";"compress/gzip";"encoding/base64";"encoding/binary";"io";"strings";"unicode/utf16")

func TestDrawingInventoryR78(t *testing.T) {
 cases:=[]struct{name,json string;ok bool}{
 {"layouts",`{"drawing":"a.dwg","inventory":"layouts"}`,true},
 {"xrefs page",`{"drawing":"a.dwg","inventory":"xrefs","limit":100,"offset":5000}`,true},
 {"no drawing",`{"inventory":"layouts"}`,false},
 {"no inventory",`{"drawing":"a.dwg"}`,false},
 {"sheet set unsupported",`{"drawing":"a.dwg","inventory":"sheet_set"}`,false},
 {"paths denied",`{"drawing":"a.dwg","inventory":"xrefs","include_paths":true}`,false},
 {"reload denied",`{"drawing":"a.dwg","inventory":"xrefs","reload":true}`,false},
 {"zero limit",`{"drawing":"a.dwg","inventory":"layouts","limit":0}`,false},
 {"excess limit",`{"drawing":"a.dwg","inventory":"layouts","limit":101}`,false},
 {"fractional offset",`{"drawing":"a.dwg","inventory":"layouts","offset":1.5}`,false},
 {"negative offset",`{"drawing":"a.dwg","inventory":"layouts","offset":-1}`,false},
 }
 for _,c:=range cases{t.Run(c.name,func(t *testing.T){if (validate("cad_drawing_inventory",decode(c.json))==nil)!=c.ok{t.Fatal("validation mismatch")}})}
 if drawingInventoryTool()["annotations"].(M)["readOnlyHint"]!=true{t.Fatal("not read only")}
}

func TestInventoryBridgeEnvelopeR78(t *testing.T){
 if !bytes.Equal(bridgeForAction("cad_drawing_inventory"),inventoryBridge)||!bytes.Equal(bridgeForAction("cad_draw"),bridge)||!bytes.Equal(bridgeForAction("cad_query_entities"),bridge){t.Fatal("routing changed")}
 for _,name:=range []string{"cad_drawing_inventory","cad_draw"}{
  src:=bridgeForAction(name);encoded,e:=encodedBridgeCommand(src);if e!=nil||len(encoded)>28000{t.Fatal(name,e,len(encoded))}
  raw,e:=base64.StdEncoding.DecodeString(encoded);if e!=nil{t.Fatal(e)}
  u:=make([]uint16,len(raw)/2);for i:=range u{u[i]=binary.LittleEndian.Uint16(raw[i*2:])}
  code:=string(utf16.Decode(u));if !strings.HasPrefix(code,bridgeLoaderStart)||!strings.HasSuffix(code,bridgeLoaderEnd){t.Fatal("envelope")}
  compressed,e:=base64.StdEncoding.DecodeString(strings.TrimSuffix(strings.TrimPrefix(code,bridgeLoaderStart),bridgeLoaderEnd));if e!=nil{t.Fatal(e)}
  z,e:=gzip.NewReader(bytes.NewReader(compressed));if e!=nil{t.Fatal(e)}
  actual,e:=io.ReadAll(z);z.Close();if e!=nil||!bytes.Equal(actual,src){t.Fatal("script roundtrip")}
 }
 for _,x:=range []string{"CheckWrite","StartUndoMark","XRefDatabase","AttachExternalReference","Get-Content","Test-Path","\x27cad_draw\x27"}{if strings.Contains(string(inventoryBridge),x){t.Fatal("inventory contains forbidden operation",x)}}
}

func TestDrawingInventoryCatalogR104(t *testing.T) {
 for _,mode:=range []string{"layers","blocks","dim_styles","text_styles","linetypes"} {
  t.Run(mode,func(t *testing.T){
   a:=M{"drawing":"fixture.dwg","inventory":mode,"limit":100.0,"offset":1.0}
   if e:=validateDrawingInventory(a);e!=nil{t.Fatal(e)}
   a["rename"]="new";if validateDrawingInventory(a)==nil{t.Fatal("mutation accepted")}
   delete(a,"rename");a["include_paths"]=true;if validateDrawingInventory(a)==nil{t.Fatal("paths accepted")}
  })
 }
 for _,mode:=range []string{"styles","fonts","materials","purge","LAYERS"} {
  if validateDrawingInventory(M{"drawing":"fixture.dwg","inventory":mode})==nil{t.Fatal("unexpected mode",mode)}
 }
 props:=drawingInventoryTool()["inputSchema"].(M)["properties"].(M)
 modes:=props["inventory"].(M)["enum"].([]string)
 if len(modes)!=7{t.Fatal("schema mode count",modes)}
 for _,mode:=range drawingInventoryModes{if !queryIn(mode,modes){t.Fatal("missing schema mode",mode)}}
}
