package main

import "testing"

// All shape coordinates (not only center and radius independently) must remain
// inside the same finite 1e9 domain already enforced for native arcs.
func TestCircleBoundsReview(t *testing.T) {
    cases := []struct {
        name string
        x, y, radius float64
        allowed bool
    }{
        {"ordinary", 3000, 4000, 500, true},
        {"positive-boundary", 999999995, 0, 5, true},
        {"negative-boundary", 0, -999999995, 5, true},
        {"positive-x-overflow", 999999996, 0, 5, false},
        {"negative-y-overflow", 0, -999999996, 5, false},
        {"maximum-radius", 0, 0, 1e9, true},
        {"radius-overflow", 0, 0, 1e9+1, false},
    }
    for _, tc := range cases {
        t.Run(tc.name, func(t *testing.T) {
            s := M{"kind":"circle", "center":xy(tc.x,tc.y), "radius":tc.radius}
            shapes := []any{s}
            if got := validate("cad_draw", M{"drawing":"fixture.dwg","shapes":shapes}) == nil; got != tc.allowed {
                t.Fatalf("legacy MCP: expected %v, got %v", tc.allowed, got)
            }
            if _, err := expandNativePlan(M{"shapes":shapes}); (err == nil) != tc.allowed {
                t.Fatalf("native planner: expected %v, got %v (%v)", tc.allowed, err == nil, err)
            }
        })
    }
}
