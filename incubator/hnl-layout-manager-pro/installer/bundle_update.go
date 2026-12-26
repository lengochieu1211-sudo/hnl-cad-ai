package main

import (
 "crypto/sha256"
 "fmt"
 "io"
 "os"
 "path/filepath"
 "strings"
)

// Only exactly our prior TEST bundle format is eligible for a backup/replace.
// Unknown files, altered DLLs, links and nonmatching manifests are never moved.
func existingOwnedBundle(root string,t Target)(string,error){
 st,e:=os.Lstat(root);if e!=nil{return "",e}
 if !st.IsDir()||st.Mode()&os.ModeSymlink!=0{return "",fmt.Errorf("not a regular TEST bundle directory")}
 if _,e:=os.Readlink(root);e==nil{return "",fmt.Errorf("linked TEST bundle root")}
 allowed:=map[string]bool{"PackageContents.xml":true,"BUILD_INFO.txt":true,"Contents":true,filepath.Join("Contents","Windows"):true,filepath.Join("Contents","Windows","HnlLayout.dll"):true}
 e=filepath.WalkDir(root,func(p string,d os.DirEntry,err error)error{
  if err!=nil{return err};if p==root{return nil}
  rel,e:=filepath.Rel(root,p);if e!=nil{return e}
  if _,e:=os.Readlink(p);e==nil{return fmt.Errorf("linked TEST bundle entry: %s",rel)}
  if !allowed[rel]||d.Type()&os.ModeSymlink!=0{return fmt.Errorf("unrecognized TEST bundle entry: %s",rel)}
  return nil
 })
 if e!=nil{return "",e}
 read:=func(p string,max int64)([]byte,error){
  st,e:=os.Lstat(p);if e!=nil||!st.Mode().IsRegular()||st.Size()>max{return nil,fmt.Errorf("unrecognized or oversized %s",filepath.Base(p))}
  f,e:=os.Open(p);if e!=nil{return nil,e};defer f.Close();return io.ReadAll(io.LimitReader(f,max+1))
 }
 xml,e:=read(filepath.Join(root,"PackageContents.xml"),16384);if e!=nil||string(xml)!=manifest(t){return "",fmt.Errorf("existing manifest not exact known LMP TEST manifest")}
 info,e:=read(filepath.Join(root,"BUILD_INFO.txt"),4096);if e!=nil{return "",e}
 fields:=map[string]string{}
 for _,line:=range strings.Split(strings.TrimSpace(string(info)),"\n"){parts:=strings.SplitN(strings.TrimSpace(line),"=",2);if len(parts)!=2||fields[parts[0]]!=""{return "",fmt.Errorf("invalid existing build metadata")};fields[parts[0]]=parts[1]}
 if fields["Build"]!="PASS"||fields["Runtime"]!="PENDING"||fields["Year"]!=fmt.Sprint(t.Year)||fields["Framework"]==""||(fields["Framework"]!=t.Framework&&fields["Framework"]!=t.Updated){return "",fmt.Errorf("existing TEST bundle metadata mismatch")}
 dll,e:=read(dllPath(root),64*1024*1024);if e!=nil{return "",e}
 digest:=fmt.Sprintf("%x",sha256.Sum256(dll))
 if !strings.EqualFold(fields["DLL_SHA256"],digest){return "",fmt.Errorf("existing TEST DLL SHA256 mismatch")}
 // Fingerprint includes manifest, metadata and bytes checked above; re-read before rename.
 return fmt.Sprintf("%x",sha256.Sum256(append(append([]byte{},xml...),append(info,dll...)...))),nil
}
