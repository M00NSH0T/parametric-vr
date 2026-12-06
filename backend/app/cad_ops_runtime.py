"""Kernel operations used by persisted, editable CAD feature histories (mm/Z-up)."""
from math import cos, sin, pi, radians
from build123d import (Axis, Plane, Vector, Part, ShapeList, GeomType, mirror, fillet,
                      chamfer, Helix, Circle, Polyline, Spline, make_face, sweep,
                      Cylinder, Align, Pos, split, Keep)


def apply_operation(shape, operation, settings):
    if not settings.get("enabled", 1):
        return shape
    if operation == "mirror":
        normal = {"YZ": (1, 0, 0), "XZ": (0, 1, 0), "XY": (0, 0, 1)}[settings["plane"]]
        plane = Plane(origin=Vector(normal) * settings["offset"], z_dir=normal)
        if settings["linked"]:
            # Maintain one side of the design and reflect that side. Unioning
            # two complete asymmetric parts can silently fill mirrored holes.
            source=split(shape,bisect_by=plane,keep=Keep.BOTTOM if settings.get('keep_side','negative')=='negative' else Keep.TOP)
            if not source.solids():raise ValueError('The chosen symmetry side has no material')
            result=source+mirror(source,about=plane)
        else:result=mirror(shape,about=plane)
    elif operation in ("fillet", "chamfer"):
        edges = shape.edges()
        scope = settings["edges"]
        if scope == "vertical":
            edges = edges.filter_by(Axis.Z)
        elif scope in ("top", "bottom"):
            bounds = shape.bounding_box()
            z = bounds.max.Z if scope == "top" else bounds.min.Z
            edges = ShapeList(e for e in edges if abs(e.center().Z - z) < 1e-5)
        if not edges:
            raise ValueError("No edges in this scope; choose another edge set")
        result = fillet(edges, settings["radius"]) if operation == "fillet" else chamfer(edges, settings["radius"])
    elif operation == "taper":
        from OCP.BRepOffsetAPI import BRepOffsetAPI_DraftAngle
        from OCP.gp import gp_Dir, gp_Pln, gp_Pnt
        draft = BRepOffsetAPI_DraftAngle(shape.wrapped)
        neutral = gp_Pln(gp_Pnt(0, 0, shape.bounding_box().min.Z), gp_Dir(0, 0, 1))
        count = 0
        for face in shape.faces():
            if face.geom_type in (GeomType.PLANE, GeomType.CYLINDER) and abs(face.normal_at().Z) < .01:
                draft.Add(face.wrapped, gp_Dir(0, 0, 1), radians(settings["angle"]), neutral)
                count += 1
        if not count:
            raise ValueError("No vertical planar/cylindrical faces available for taper")
        draft.Build()
        if not draft.IsDone():
            raise ValueError("Taper failed; reduce the angle or simplify the affected faces")
        result = Part(draft.Shape())
    elif operation == "thread":
        thread = make_thread(settings)
        if settings.get("internal"):
            result=shape-thread
        else:
            diameter=settings['diameter']
            if not any(face.geom_type==GeomType.CYLINDER and abs(face.bounding_box().size.X-diameter)<.01 and abs(face.bounding_box().size.Y-diameter)<.01 for face in shape.faces()):
                raise ValueError("External thread diameter must match a cylindrical surface on the source")
            envelope=Cylinder(diameter/2,settings['length'],align=(Align.CENTER,Align.CENTER,Align.MIN))
            result=(shape-envelope)+thread
    else:
        raise ValueError("Unsupported CAD operation")
    if not result.is_valid or not result.solids():
        raise ValueError("Operation did not produce a valid solid; original design retained")
    return result


def make_thread(p):
    from bd_warehouse.thread import IsoThread
    diameter, pitch, height = p["diameter"], p["pitch"], p["length"]
    if height / pitch > 40 or pitch >= diameter / 2:
        raise ValueError("Use at most 40 turns and a pitch below half the diameter")
    ridge=IsoThread(major_diameter=diameter,pitch=pitch,length=height,external=True,
                    hand='left' if p.get('left_hand',0) else 'right',end_finishes=('square','square'))
    # Keep core/ridge surfaces away from exact tangency, which is unstable in
    # OCCT booleans. Warehouse interference provides positive material overlap.
    core=Cylinder(ridge.min_radius-.05,height,align=(Align.CENTER,Align.CENTER,Align.MIN))
    result=core.fuse(*ridge.solids())
    if not result.is_valid or len(result.solids()) != 1:
        raise ValueError("Thread did not fuse into one printable solid")
    return result


def make_curve(p, kind):
    turns = p["turns"]
    if p["wire_diameter"] >= p["pitch"] and kind == "helix":
        raise ValueError("Pitch must exceed the wire diameter to avoid self-intersection")
    if kind == "helix":
        path = Helix(pitch=p["pitch"], height=p["pitch"] * turns, radius=p["radius"], lefthand=bool(p.get("left_hand", 0)))
    else:
        points = []
        for i in range(int(turns * 48) + 1):
            t = i / 48
            radius = p["radius"] + p["pitch"] * t
            points.append((radius * cos(2*pi*t), radius * sin(2*pi*t), 0))
        path = Spline(*points)
    section = Plane(origin=path @ 0, z_dir=path % 0) * Circle(p["wire_diameter"] / 2)
    shape = sweep(section, path, is_frenet=True)
    if not shape.is_valid:
        raise ValueError("Curve sweep self-intersects; increase spacing or reduce wire diameter")
    return shape
