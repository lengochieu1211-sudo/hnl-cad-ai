package main

import (
 "strings"
 "testing"
)

func TestDrawingRevisionGuardR58(t *testing.T) {
 s:=string(paletteSource)
 for _,v:=range []string{"ObjectModified+=RevisionObjectChanged","ObjectAppended+=RevisionObjectChanged","ObjectErased+=RevisionObjectErased","ObjectUnappended+=RevisionObjectChanged","ObjectReappended+=RevisionObjectChanged","DocumentToBeDestroyed+=RevisionDocumentClosing","ObjectModified-=RevisionObjectChanged","ObjectAppended-=RevisionObjectChanged","ObjectErased-=RevisionObjectErased","ObjectUnappended-=RevisionObjectChanged","ObjectReappended-=RevisionObjectChanged","DocumentToBeDestroyed-=RevisionDocumentClosing","StartRevisionWatch(target)","!RevisionMatches(current)","!RevisionMatches(doc)","selectionSnapshot=json.Serialize(selectedGeometry)"}{if !strings.Contains(s,v){t.Fatalf("missing revision contract: %s",v)}}
 i:=strings.Index(s,"internal void ApplyQueued()");if i<0{t.Fatal("missing apply")};q:=s[i:];g:=strings.Index(q,"!RevisionMatches(doc)");w:=strings.Index(q,"DrawPlan(doc,data");if g<0||w<0||g>w{t.Fatal("write before revision gate")}
}
