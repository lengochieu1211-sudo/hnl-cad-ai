package main
import("testing";"bytes";"compress/gzip";"encoding/base64";"encoding/binary";"io";"strings";"unicode/utf16")
func TestTypedQueryR55(t *testing.T){
 for _,tc:=range []struct{s string;ok bool}{
  {"{\"drawing\":\"a.dwg\",\"where\":[{\"field\":\"area\",\"op\":\"between\",\"value\":2000000,\"upper\":8000000}],\"expected_units\":4}",true},
  {"{\"drawing\":\"a.dwg\",\"match\":\"any\",\"where\":[{\"field\":\"closed\",\"op\":\"eq\",\"value\":false},{\"field\":\"text\",\"op\":\"contains\",\"value\":\"trần\"}]}",true},
  {"{\"drawing\":\"a.dwg\",\"where\":[{\"field\":\"area\",\"op\":\"gt\",\"value\":10000000000}]}",true},
  {"{\"drawing\":\"a.dwg\",\"where\":[{\"field\":\"closed\",\"op\":\"eq\",\"value\":\"false\"}]}",false},
  {"{\"drawing\":\"a.dwg\",\"where\":[{\"field\":\"area\",\"op\":\"between\",\"value\":2,\"upper\":1}]}",false},
  {"{\"drawing\":\"a.dwg\",\"where\":[{\"field\":\"color\",\"op\":\"eq\",\"value\":1.5}]}",false},
  {"{\"drawing\":\"a.dwg\",\"where\":[{\"field\":\"text\",\"op\":\"regex\",\"value\":\".*\"}]}",false},
  {"{\"drawing\":\"a.dwg\",\"where\":[{\"field\":\"code\",\"op\":\"eq\",\"value\":\"run\"}]}",false},
  {"{\"drawing\":\"a.dwg\",\"where\":[{\"field\":\"area\",\"op\":\"gt\",\"value\":1,\"upper\":2}]}",false},
  {"{\"drawing\":\"a.dwg\",\"where\":[]}",false},
  {"{\"drawing\":\"a.dwg\",\"match\":\"any\"}",false},
  {"{\"drawing\":\"a.dwg\",\"expected_units\":4.5}",false},
 }{if (validate("cad_query_entities",decode(tc.s))==nil)!=tc.ok{t.Fatal(tc.s)}}
}
func TestBridgeCommandRoundTripR55(t *testing.T){
 encoded,e:=encodedBridgeCommand(bridge);if e!=nil||len(encoded)>28000{t.Fatal(e,len(encoded))}
 raw,e:=base64.StdEncoding.DecodeString(encoded);if e!=nil{t.Fatal(e)};u:=make([]uint16,len(raw)/2);for i:=range u{u[i]=binary.LittleEndian.Uint16(raw[i*2:])}
 code:=string(utf16.Decode(u));if !strings.HasPrefix(code,bridgeLoaderStart)||!strings.HasSuffix(code,bridgeLoaderEnd){t.Fatal("loader envelope")}
 compressed,e:=base64.StdEncoding.DecodeString(strings.TrimSuffix(strings.TrimPrefix(code,bridgeLoaderStart),bridgeLoaderEnd));if e!=nil{t.Fatal(e)}
 z,e:=gzip.NewReader(bytes.NewReader(compressed));if e!=nil{t.Fatal(e)};defer z.Close();actual,e:=io.ReadAll(z);if e!=nil||!bytes.Equal(actual,bridge){t.Fatal("script changed")}
}
