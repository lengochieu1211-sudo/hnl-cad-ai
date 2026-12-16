package main

import (
 "math"
 "reflect"
 "testing"
)

func TestGridAxisRepresentableSeams(t *testing.T) {
 lo:=999999999.0
 hi:=math.Nextafter(lo,math.Inf(1))
 for _,tc:=range []struct{name string;lo,hi,module float64}{
  {"rounded boundary",lo,hi,(hi-lo)/16},
  {"duplicate interior",lo,lo+4*(hi-lo),(hi-lo)/4},
  {"nan",0,100,math.NaN()},
  {"infinite span",0,math.Inf(1),600},
  {"infinite module",0,100,math.Inf(1)},
 }{
  t.Run(tc.name,func(t *testing.T){
   got,err:=gridAxis(tc.lo,tc.hi,tc.module)
   if err==nil||got!=nil{t.Fatal("invalid grid returned",got,err)}
  })
 }
 for _,tc:=range []struct{name string;lo,hi,module float64;want []float64}{
  {"exact",0,1200,600,[]float64{600}},
  {"balanced",0,2500,600,[]float64{350,950,1550,2150}},
  {"translated",999990000,999992500,600,[]float64{999990350,999990950,999991550,999992150}},
  {"submodule",0,500,600,nil},
 }{
  t.Run(tc.name,func(t *testing.T){
   got,err:=gridAxis(tc.lo,tc.hi,tc.module)
   if err!=nil||!reflect.DeepEqual(got,tc.want){t.Fatal(got,err)}
  })
 }
}

func TestBalancedGridRejectsUnrepresentableSeams(t *testing.T) {
 lo:=999999999.0
 hi:=math.Nextafter(lo,math.Inf(1))
 got,err:=balancedGrid(M{"kind":"ceiling_grid","start":xy(lo,0),"end":xy(hi,1200),"module_x":(hi-lo)/16,"module_y":600.0})
 if err==nil||got!=nil{t.Fatal("partial invalid plan returned",got,err)}
}
