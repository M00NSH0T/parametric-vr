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
    elif operation in ("hole", "pocket", "boss"):
        result = placed_feature(shape, operation, settings)
    else:
        raise ValueError("Unsupported CAD operation")
    if not result.is_valid or not result.solids():
        raise ValueError("Operation did not produce a valid solid; original design retained")
    return result


def feature_planes(settings):
    """Placement frames for a face-placed feature: one, or a circular pattern.

    The picked point is the feature centre (count 1) or the pattern centre.
    z points out of the picked face; x is a stable in-face direction rotated by
    ``angle`` so slots and patterns can be clocked.
    """
    n = Vector(settings["nx"], settings["ny"], settings["nz"])
    if n.length < 1e-6:
        raise ValueError("Feature direction is zero; pick a face again")
    n = n.normalized()
    ref = Vector(0, 0, 1) if abs(n.Z) < .9 else Vector(1, 0, 0)
    x0 = ref.cross(n).normalized()
    y0 = n.cross(x0)
    centre = Vector(settings["x"], settings["y"], settings["z"])
    count = max(1, int(round(settings.get("count", 1))))
    radius = settings.get("pattern_radius", 0) if count > 1 else 0
    base = radians(settings.get("angle", 0))
    planes = []
    for i in range(count):
        a = base + 2 * pi * i / count
        x_dir = x0 * cos(a) + y0 * sin(a)
        origin = centre + x_dir * radius
        planes.append(Plane(origin=origin, x_dir=x_dir if count == 1 else x0 * cos(base) + y0 * sin(base), z_dir=n))
    return symmetric_copies(planes, settings)


def symmetric_copies(planes, settings):
    """Repeat feature frames around the vertical axis through (cx, cy), then mirror them across
    x = cx and/or y = cy (mirror code 1 = X, 2 = Y, 3 = both). Same rule as AssemblySystem's
    mate candidates, which must find every copy."""
    cx, cy = settings.get("cx", 0), settings.get("cy", 0)
    repeat = max(1, int(round(settings.get("repeat", 1))))
    code = int(round(settings.get("mirror", 0)))

    def turn(v, a, about=None):
        x, y = (v.X - cx, v.Y - cy) if about else (v.X, v.Y)
        x, y = x * cos(a) - y * sin(a), x * sin(a) + y * cos(a)
        return Vector(x + cx, y + cy, v.Z) if about else Vector(x, y, v.Z)

    def flip(v, axis, point=False):
        if axis == 0:
            return Vector(2 * cx - v.X if point else -v.X, v.Y, v.Z)
        return Vector(v.X, 2 * cy - v.Y if point else -v.Y, v.Z)

    copies = [Plane(origin=turn(p.origin, 2 * pi * k / repeat, True), x_dir=turn(p.x_dir, 2 * pi * k / repeat),
                    z_dir=turn(p.z_dir, 2 * pi * k / repeat)) for k in range(repeat) for p in planes]
    for axis in (0, 1):
        if code & (1 << axis):
            copies += [Plane(origin=flip(p.origin, axis, True), x_dir=flip(p.x_dir, axis), z_dir=flip(p.z_dir, axis)) for p in copies]
    return copies


def placed_feature(shape, operation, settings):
    from build123d import Box, SlotOverall, extrude
    bounds = shape.bounding_box()
    reach = bounds.diagonal * 2 + 10
    tools = []
    for plane in feature_planes(settings):
        if operation == "boss":
            embed = min(1.0, settings["height"])  # overlap the face so the boss fuses
            tool = Cylinder(settings["diameter"] / 2, settings["height"] + embed, align=(Align.CENTER, Align.CENTER, Align.MIN))
            tools.append(plane * Pos(0, 0, -embed) * tool)
            continue
        depth = settings["depth"] if settings["depth"] > 0 else reach
        lead = .5  # start just outside the face so coplanar cuts stay robust
        if operation == "hole":
            tool = Cylinder(settings["diameter"] / 2, depth + lead, align=(Align.CENTER, Align.CENTER, Align.MAX))
        elif settings.get("rounded", 1) and settings["length"] > settings["width"]:
            tool = extrude(SlotOverall(settings["length"], settings["width"]), amount=-(depth + lead))
        else:
            tool = Box(settings["length"], settings["width"], depth + lead, align=(Align.CENTER, Align.CENTER, Align.MAX))
        tools.append(plane * Pos(0, 0, lead) * tool)
    before = shape.volume
    result = shape
    for tool in tools:
        result = result + tool if operation == "boss" else result - tool
    if operation == "boss":
        if len(result.solids()) != 1:
            raise ValueError("The boss must touch the part; pick a point on a face")
    elif abs(result.volume - before) < 1e-6:
        raise ValueError("The cut does not reach the part; pick a point on a face")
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
