package main

import (
	"bytes"
	"errors"
	"os"
	"path/filepath"
	"runtime"
	"testing"
)

func TestClientConfigSnapshotGuard(t *testing.T) {
	file := func(t *testing.T) string { t.Helper(); return filepath.Join(t.TempDir(),"config.toml") }
	putFixture := func(t *testing.T,p string,b []byte) {
		t.Helper()
		if err := put(p,b); err != nil { t.Fatal(err) }
	}
	verify := func(t *testing.T,p string,b []byte) {
		t.Helper()
		if err := verifyBytes(p,b); err != nil { t.Fatal(err) }
	}
	noBackup := func(t *testing.T,p string) {
		t.Helper()
		matches,err:=filepath.Glob(p+".hnl-backup-*")
		if err!=nil || len(matches)!=0 { t.Fatal("unexpected backup",err) }
	}
	snapshot := func(t *testing.T,p string) clientConfigSnapshot {
		t.Helper()
		s,err:=readClientConfigSnapshot(p)
		if err!=nil {t.Fatal(err)}
		return s
	}
	orig:=[]byte("model = \"fixture-one\"\n")
	modified:=[]byte("model = \"fixture-two\"\n")
	next:=[]byte("replacement fixture")
	t.Run("stale content",func(t *testing.T){
		p:=file(t);putFixture(t,p,orig);s:=snapshot(t,p)
		if err:=os.WriteFile(p,modified,0600);err!=nil{t.Fatal(err)}
		if err:=writeClientConfigSnapshot(p,s,next);!errors.Is(err,errClientConfigChanged){t.Fatal("stale snapshot accepted",err)}
		verify(t,p,modified);noBackup(t,p)
	})
	t.Run("replaced identity same bytes",func(t *testing.T){
		p:=file(t);putFixture(t,p,orig);s:=snapshot(t,p)
		putFixture(t,p,orig)
		if err:=writeClientConfigSnapshot(p,s,next);!errors.Is(err,errClientConfigChanged){t.Fatal("replaced snapshot accepted",err)}
		verify(t,p,orig);noBackup(t,p)
	})
	t.Run("missing becomes present",func(t *testing.T){
		p:=file(t)
		s,err:=readClientConfigSnapshot(p)
		if !os.IsNotExist(err){t.Fatal(err)}
		putFixture(t,p,orig)
		if err=writeClientConfigSnapshot(p,s,next);!errors.Is(err,errClientConfigChanged){t.Fatal("new file overwritten",err)}
		verify(t,p,orig);noBackup(t,p)
	})
	t.Run("existing disappears",func(t *testing.T){
		p:=file(t);putFixture(t,p,orig);s:=snapshot(t,p)
		if err:=os.Remove(p);err!=nil{t.Fatal(err)}
		if err:=writeClientConfigSnapshot(p,s,next);!errors.Is(err,errClientConfigChanged){t.Fatal("missing file recreated",err)}
		if _,err:=os.Stat(p);!os.IsNotExist(err){t.Fatal("unexpected file",err)}
		noBackup(t,p)
	})
	t.Run("TOML oversized input",func(t *testing.T){
		p:=file(t);b:=bytes.Repeat([]byte(" "),clientConfigLimit+1);putFixture(t,p,b)
		if err:=tomlConfig(p,"fixture.exe");!errors.Is(err,errClientConfigSize){t.Fatal("oversized file accepted",err)}
		verify(t,p,b);noBackup(t,p)
	})
	t.Run("TOML directory",func(t *testing.T){
		p:=file(t)
		if err:=os.Mkdir(p,0700);err!=nil{t.Fatal(err)}
		if err:=tomlConfig(p,"fixture.exe");!errors.Is(err,errClientConfigSize){t.Fatal("directory accepted",err)}
		noBackup(t,p)
	})
	t.Run("TOML link",func(t *testing.T){
		p:=file(t);target:=filepath.Join(t.TempDir(),"original.toml");putFixture(t,target,orig)
		if err:=os.Symlink(target,p);err!=nil{
			if runtime.GOOS=="windows"{t.Skipf("Windows symlink fixture unavailable: %v",err)}
			t.Fatal(err)
		}
		if err:=tomlConfig(p,"fixture.exe");!errors.Is(err,errClientConfigSize){t.Fatal("symlink accepted",err)}
		verify(t,target,orig);noBackup(t,p)
	})
	t.Run("TOML invalid UTF8",func(t *testing.T){
		p:=file(t);b:=[]byte{255,10};putFixture(t,p,b)
		if err:=tomlConfig(p,"fixture.exe");err==nil{t.Fatal("invalid encoding accepted")}
		verify(t,p,b);noBackup(t,p)
	})
	t.Run("TOML NUL",func(t *testing.T){
		p:=file(t);b:=[]byte{'x',0};putFixture(t,p,b)
		if err:=tomlConfig(p,"fixture.exe");err==nil{t.Fatal("NUL accepted")}
		verify(t,p,b);noBackup(t,p)
	})
	t.Run("TOML oversized output",func(t *testing.T){
		p:=file(t);b:=bytes.Repeat([]byte(" "),clientConfigLimit);putFixture(t,p,b)
		if err:=tomlConfig(p,"fixture.exe");!errors.Is(err,errClientConfigSize){t.Fatal("oversized output accepted",err)}
		verify(t,p,b);noBackup(t,p)
	})
	t.Run("JSON oversized output",func(t *testing.T){
		p:=filepath.Join(t.TempDir(),"config.json")
		prefix,suffix:=[]byte(`{"payload":"`),[]byte(`"}`)
		b:=append(append(prefix,bytes.Repeat([]byte("a"),clientConfigLimit-len(prefix)-len(suffix))...),suffix...)
		putFixture(t,p,b)
		if err:=jsonConfig(p,"fixture.exe");!errors.Is(err,errClientConfigSize){t.Fatal("oversized JSON output accepted",err)}
		verify(t,p,b);noBackup(t,p)
	})
	t.Run("TOML exact backup and idempotent",func(t *testing.T){
		p:=file(t);putFixture(t,p,orig)
		if err:=tomlConfig(p,"fixture.exe");err!=nil{t.Fatal(err)}
		first,err:=os.ReadFile(p)
		if err!=nil||!bytes.HasPrefix(first,orig)||!bytes.Contains(first,[]byte("[mcp_servers.hnl_cad]")){t.Fatal("existing TOML changed or missing entry",err)}
		if err=tomlConfig(p,"fixture.exe");err!=nil{t.Fatal(err)}
		verify(t,p,first)
		matches,err:=filepath.Glob(p+".hnl-backup-*")
		if err!=nil||len(matches)!=1{t.Fatal("unexpected backups",err)}
		verify(t,matches[0],orig)
	})
}
