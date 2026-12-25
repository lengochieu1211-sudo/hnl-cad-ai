"""Synthetic OCS/WCS contract for the lightweight Polyline boundary adapter.
Run from any directory: python tests/ocs_boundary_contract.py.
This test does not emulate the AutoCAD managed API or claim host runtime parity.
"""
from pathlib import Path
import unittest

SOURCE = Path(__file__).resolve().parents[1] / "src/HNL.VXT.AutoCAD/BoundarySampler.cs"


class OcsBoundaryContract(unittest.TestCase):
    def test_adapter_keeps_bulge_sampling_local_before_transform(self):
        s = SOURCE.read_text(encoding="utf-8")
        body = s.split("public static bool TryFromPolyline(Polyline", 1)[1].split(
            "public static bool TryFromPolyline2d", 1
        )[0]
        self.assertIn("Matrix3d.PlaneToWorld(polyline.Normal)", body)
        self.assertIn("VxtBulgeSampler.SampleSegment(start, end, bulge)", body)
        self.assertIn("new Point3d(sample.X, sample.Y, elevation).TransformBy(planeToWorld)", body)
        self.assertIn("points.Add(new Point2(world.X, world.Y))", body)

    def test_mirrored_u_world_coordinates_differ_from_ocs(self):
        # AutoCAD OCS basis for normal (0,0,-1) is (-X,+Y,-Z).
        vertices = [(10, 0), (110, 0), (110, 100), (80, 100),
                    (80, 30), (40, 30), (40, 100), (10, 100)]
        world = [(-x, y) for x, y in vertices]
        self.assertEqual(min(x for x, _ in world), -110)
        self.assertEqual(max(x for x, _ in world), -10)
        self.assertEqual(world[4:6], [(-80, 30), (-40, 30)])
        old_mixed_open_loop = vertices[:-1] + [world[-1]]
        self.assertNotEqual(old_mixed_open_loop, world)


if __name__ == "__main__":
    unittest.main()
