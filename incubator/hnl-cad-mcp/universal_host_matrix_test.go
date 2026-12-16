package main

// R105 isolated planning metadata. Not an installer selector, registry probe,
// binary loader, runtime detector, or evidence of actual host compatibility.
type universalHost struct {
 Year int
 Series string
 Runtime string
 Wave string
 Configured bool
}

var universalHosts = [...]universalHost{
 {2013,"R19.0","net40","legacy",false},
 {2014,"R19.1","net40","legacy",false},
 {2015,"R20.0","net45","legacy",false},
 {2016,"R20.1","net45","legacy",false},
 {2017,"R21.0","net46","legacy",false},
 {2018,"R22.0","net46","legacy",false},
 {2019,"R23.0","net47","legacy",false},
 {2020,"R23.1","net47","legacy",false},
 {2021,"R24.0","net48","first",false},
 {2022,"R24.1","net48","first",false},
 {2023,"R24.2","net48","first",true},
 {2024,"R24.3","net48","first",true},
 {2025,"R25.0","update-dependent","first",false},
 {2026,"R25.1","update-dependent","first",false},
 {2027,"R26.0","net10","first",false},
}

// Exact series only. This function is for test/planning and never
// authorizes installation or loading an assembly.
func universalHostForSeries(series string) (universalHost,bool) {
 for _,h:=range universalHosts {if h.Series==series{return h,true}}
 return universalHost{},false
}

// Returns the documented framework family for the supplied release and
// update tuple; it does not inspect an installed host. Callers must not
// infer an update tuple from the product year or use this as load consent.
func universalRuntimeForUpdate(series string, major,minor int) (string,bool) {
 h,ok:=universalHostForSeries(series)
 if !ok || major<0 || minor<0{return "",false}
 if h.Runtime!="update-dependent"{return h.Runtime,true}
 // The documented transition is 2025.1.4 / 2026.1.2.
 // Unknown update branches beyond 1 are deliberately not inferred.
 if major>1 || (major==0 && minor!=0){return "",false}
 if major==0{return "net8",true}
 threshold:=4
 if h.Year==2026{threshold=2}
 if minor>=threshold{return "net10",true}
 return "net8",true
}
