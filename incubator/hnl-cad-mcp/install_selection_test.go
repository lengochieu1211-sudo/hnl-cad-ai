package main

import "testing"

func TestInvalidInstallSelection(t *testing.T) {
	for _, mask := range []int{-1, 8, 999} {
		if e := installSelected(mask); e == nil || e.Error() != "Invalid AI selection" {
			t.Fatalf("mask %d: %v", mask, e)
		}
	}
}
