"""Kernel operations used by persisted, editable CAD feature histories (mm/Z-up)."""
from math import cos, sin, pi, radians
from build123d import (Axis, Plane, Vector, Part, ShapeList, GeomType, mirror, fillet, scale,
                      chamfer, Helix, Circle, Polyline, Spline, make_face, sweep,
                      Cylinder, Align, Pos, split, Keep, Rot, offset, Kind, revolve, Location)


def place_shape(shape, matrix):
    """Move a shape by a rigid 3x4 row-major matrix (rotation | translation in mm)."""
    from OCP.gp import gp_Trsf
    from OCP.TopLoc import TopLoc_Location
    trsf = gp_Trsf()
    trsf.SetValues(*[float(v) for v in matrix])
    return shape.moved(Location(TopLoc_Location(trsf)))


def combine_shapes(shape, tool, mode):
    """Boolean of two parts: 0 union, 1 cut (tool removed), 2 intersect (common volume)."""
    mode = int(round(mode))
    result = shape + tool if mode == 0 else shape - tool if mode == 1 else shape & tool
    # HSET-39: Join makes one part to print; parts that do not touch would stay separate pieces inside it.
    if mode == 0 and len(result.solids()) > len(shape.solids()):
        raise ValueError("The parts don't touch, so they can't become one part · move them together first (Snap on closes faces flush)")
    if not result.solids():
        raise ValueError("The parts do not overlap" if mode == 2 else "The cut removed the whole part")
    return result


def apply_operation(shape, operation, settings):
    if not settings.get("enabled", 1):
        return shape
    if operation == "combine":
        return combine_shapes(shape, settings["tool"], settings.get("mode", 0))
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
        elif scope == "picked":
            # Edges the user pointed at: the edge nearest each picked point, within 3 mm.
            chosen = []
            for p in settings.get("edge_points", []):
                point = Vector(*p)
                near = min(edges, key=lambda e: e.distance_to(point))
                if near.distance_to(point) > 3:
                    raise ValueError("A picked point is not on an edge any more; pick the edges again")
                if not any(near.is_same(c) for c in chosen):
                    chosen.append(near)
            edges = ShapeList(chosen)
        elif scope == "face":
            # Every edge round the picked face where it meets another face at an angle (Fusion / Onshape fillet by
            # face); smooth (tangent) joins and seams are left alone.
            chosen = []
            for point, normal in picked_faces(settings):
                face = picked_face(shape, point, normal)
                for e in face.edges():
                    if creased(shape, face, e) and not any(e.is_same(c) for c in chosen):
                        chosen.append(e)
            edges = ShapeList(chosen)
        if not edges:
            raise ValueError("No edges in this scope; choose another edge set")
        word = "round" if operation == "fillet" else "bevel"

        def finish(size):
            out = fillet(edges, size) if operation == "fillet" else chamfer(edges, size)
            if not out.is_valid or len(out.solids()) != 1:
                raise ValueError("invalid")
            return out
        try:
            result = finish(settings["radius"])
        except Exception as exc:
            # A round of exactly half a bar's width (a full-round end) is the kernel's limit and fails;
            # 0.001 mm under it builds, with no flat anyone could see.
            result = None
            if settings["radius"] > .01:
                try:
                    result = finish(settings["radius"] - .001)
                except Exception:
                    result = None
            if result is None:
                raise ValueError(f"A {settings['radius']:g} mm {word} does not fit these edges; try a smaller size") from exc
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
    elif operation == "groove":
        result = groove_feature(shape, settings)
    elif operation == "pull":
        result = pull_face(shape, settings)
    elif operation == "profile":
        result = profile_feature(shape, settings)
    elif operation == "shell":
        result = shell_part(shape, settings)
    elif operation == "scale":
        # Uniform about the origin: the base centre of every template, so the part grows up from where it stands.
        result = scale(shape, by=settings["percent"] / 100)
    elif operation == "array":
        result = array_part(shape, settings)
    elif operation == "sweep":
        before = len(shape.solids())
        result = shape + make_sweep(settings["path"], settings)
        if len(result.solids()) > before:
            raise ValueError("Start the path on the part's surface so the sweep joins it")
    else:
        raise ValueError("Unsupported CAD operation")
    if not result.is_valid or not result.solids():
        raise ValueError("Operation did not produce a valid solid; original design retained")
    return result


def shell_part(shape, settings):
    """Hollow the part to a wall thickness (SOLIDWORKS / Fusion Shell). open: 0 sealed (a closed void inside),
    1 top face open, 2 bottom face open, 3 the faces the user picked open (any number, flat or curved), so a
    cube can be a closed box, a 5-sided box or a 4-sided tube. Works on any solid the kernel can offset."""
    thickness = settings["thickness"]
    open_face = int(round(settings.get("open", 1)))
    size = shape.bounding_box().size
    if thickness * 2 >= min(size.X, size.Y, size.Z):
        raise ValueError("Wall thickness must be less than half the part's smallest size")
    if open_face == 3:
        openings = [picked_face(shape, p, n) for p, n in settings.get("openings", [])]
        if not openings:
            raise ValueError("Pick the faces to leave open first")
    elif open_face in (1, 2):
        openings = [shape.faces().sort_by(Axis.Z)[-1 if open_face == 1 else 0]]
    else:
        openings = []
    before = shape.volume
    problem = None
    # Sharp inner corners first (a box stays a box); rounded ones when the kernel cannot meet the walls there.
    for kind in (Kind.INTERSECTION, Kind.ARC):
        try:
            if openings:
                result = offset(shape, amount=-thickness, openings=openings, kind=kind)
            else:
                result = shape - offset(shape, amount=-thickness, kind=kind)  # sealed: the void is the part shrunk
            if result.is_valid and len(result.solids()) == 1 and 0 < result.volume < before - 1e-6:
                return result
            problem = "the result was not one solid"
        except Exception as exc:  # the kernel's offset can refuse small rounds or tight corners
            problem = str(exc) or type(exc).__name__
    raise ValueError("Could not hollow this shape at " + f"{thickness:g}" + " mm (" + problem + "); try a thinner wall, "
                     "or rounds larger than the wall")


def array_part(shape, settings):
    """Copies of the whole part fused together: in a row (mode 0) spaced along X, Y or Z
    (axis 0/1/2), or around the vertical axis through (cx, cy) over the given angle (mode 1)."""
    count = int(round(settings["count"]))
    if count < 2:
        return shape
    copies = []
    if int(round(settings.get("mode", 0))) == 0:
        direction = [(1, 0, 0), (0, 1, 0), (0, 0, 1)][int(round(settings.get("axis", 0)))]
        for i in range(1, count):
            d = settings["spacing"] * i
            copies.append(Pos(direction[0] * d, direction[1] * d, direction[2] * d) * shape)
    else:
        cx, cy, total = settings.get("cx", 0), settings.get("cy", 0), settings.get("angle", 360)
        step = total / count if abs(abs(total) - 360) < 1e-6 else total / (count - 1)
        for i in range(1, count):
            copies.append(Pos(cx, cy, 0) * (Rot(0, 0, step * i) * (Pos(-cx, -cy, 0) * shape)))
    result = shape
    for copy in copies:
        result = result + copy
    return result


def make_revolve(settings):
    """A new part turned from a half-profile: points (radius, height) in mm, revolved about Z."""
    points = [(max(0.0, r), z) for r, z in settings["points"]]
    if len(points) < 3:
        raise ValueError("Draw at least three profile points")
    if max(r for r, _ in points) <= 0:
        raise ValueError("The profile must reach away from the axis")
    wire_points = [Vector(r, 0, z) for r, z in points]
    face = make_face(Polyline(*wire_points, close=True))
    angle = settings.get("angle", 360)
    return revolve(face, Axis.Z, revolution_arc=angle)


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


def picked_faces(settings):
    """The (point, normal) of every face the user picked: the newer ``faces`` list, else the single ``face``."""
    if settings.get("faces"):
        return [(tuple(p), tuple(n)) for p, n in settings["faces"]]
    return [(settings["face"], settings["face_normal"])]


def picked_face(shape, point, normal, planar=False):
    """The face the user picked: the nearest face within 1 mm of the point whose outward normal there
    agrees with the picked normal (so the inside and outside of a thin wall are told apart)."""
    p, n = Vector(*point), Vector(*normal).normalized()
    best = None
    for face in shape.faces():
        if planar and face.geom_type != GeomType.PLANE:
            continue
        distance = face.distance_to(p)
        if distance > 1 or (best is not None and distance >= best[0]):
            continue
        try:
            if face.normal_at(p).dot(n) < .7:
                continue
        except Exception:
            continue
        best = (distance, face)
    if best is None:
        raise ValueError("The picked face is not there any more (or is not flat); pick it again")
    return best[1]


def creased(shape, face, edge):
    """True when the edge joins the face to another face at more than about 10 degrees."""
    middle = edge.position_at(.5)
    for other in shape.faces():
        if other.is_same(face) or not any(edge.is_same(e) for e in other.edges()):
            continue
        return face.normal_at(middle).dot(other.normal_at(middle)) < .985
    return False  # a seam inside one face


def pull_face(shape, settings):
    """Press-pull a flat face (Fusion Press Pull, Onshape Move/Offset Face, SpaceClaim Pull, SketchUp
    Push/Pull): the whole face moves out by distance (material added) or in (removed), holes in it
    and all. Works on any part, imported ones included."""
    from build123d import extrude
    distance = settings["distance"]
    if abs(distance) < .01:
        raise ValueError("Pull the face by more than zero")
    picks = [((settings["x"], settings["y"], settings["z"]), (settings["nx"], settings["ny"], settings["nz"]))]
    picks += [(tuple(p), tuple(n)) for p, n in settings.get("more_faces", [])]
    faces = [picked_face(shape, point, normal, planar=True) for point, normal in picks]  # all found before any moves
    result = shape
    for face in faces:
        n = face.normal_at(face.position_at(.5, .5))
        tool = extrude(face, amount=abs(distance), dir=n if distance > 0 else -n)
        result = result + tool if distance > 0 else result - tool
    if len(result.solids()) != 1:
        raise ValueError("Pushing the face that far splits or removes the part; try less")
    return result


def groove_feature(shape, settings):
    """A ring groove round a round face (piston ring, O-ring seat, circlip): the cylindrical face
    nearest the picked point, cut width wide and depth deep, centred on the point's height along
    the face's own axis. An outside face gets an outside groove; a bore (normal toward the axis)
    an inside one. Plays the part of a revolve-cut, the usual CAD way to make one."""
    point = Vector(settings["x"], settings["y"], settings["z"])
    faces = [f for f in shape.faces() if f.geom_type == GeomType.CYLINDER]
    if not faces:
        raise ValueError("A groove goes round a round face; pick the curved side of a part")
    face = min(faces, key=lambda f: f.distance_to(point))
    if face.distance_to(point) > 1:
        raise ValueError("The picked point is not on a round face any more; pick the face again")
    axis = face.axis_of_rotation
    direction = axis.direction.normalized()
    centre = axis.position + direction * (point - axis.position).dot(direction)
    radius = face.radius
    width, depth = settings["width"], settings["depth"]
    if depth <= 0:
        raise ValueError("Give the groove a depth above zero")
    radial = point - centre
    outside = radial.dot(Vector(settings["nx"], settings["ny"], settings["nz"])) >= 0
    lead = .5  # reach past the surface so the cut is clean
    if outside:
        if depth >= radius:
            raise ValueError(f"The groove depth must be less than the {radius:g} mm radius")
        tool = Cylinder(radius + lead, width) - Cylinder(radius - depth, width)
    else:
        tool = Cylinder(radius + depth, width)
    before = shape.volume
    result = shape - Plane(origin=centre, z_dir=direction) * tool
    if abs(result.volume - before) < 1e-6:
        raise ValueError("The groove does not reach the part; pick a point on the round face")
    return result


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
            kind, head = int(round(settings.get("type", 0))), settings.get("head_diameter", 0)
            if kind and head <= settings["diameter"]:
                raise ValueError("The head diameter must be larger than the hole")
            if kind == 1:  # counterbore: a wider, flat-bottomed seat for a cap screw head
                tool = tool + Cylinder(head / 2, settings["head_depth"] + lead, align=(Align.CENTER, Align.CENTER, Align.MAX))
            elif kind == 2:  # countersink: a 90 degree cone for a flat-head screw
                from build123d import Cone
                sink = (head - settings["diameter"]) / 2
                tool = tool + Pos(0, 0, -lead) * Cone(settings["diameter"] / 2, head / 2, sink, align=(Align.CENTER, Align.CENTER, Align.MAX)) + \
                    Cylinder(head / 2, lead, align=(Align.CENTER, Align.CENTER, Align.MAX))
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


def sketch_plane(settings):
    """The plane the user lined up with the controller: origin, normal (out of the part)
    and an in-plane x direction, in the part's CAD frame (mm)."""
    n = Vector(settings["nx"], settings["ny"], settings["nz"])
    if n.length < 1e-6:
        raise ValueError("Sketch plane direction is zero; line the plane up again")
    n = n.normalized()
    x_dir = Vector(settings.get("xx", 1), settings.get("xy", 0), settings.get("xz", 0))
    x_dir = x_dir - n * x_dir.dot(n)
    if x_dir.length < 1e-6:
        x_dir = (Vector(0, 0, 1) if abs(n.Z) < .9 else Vector(1, 0, 0)).cross(n)
    return Plane(origin=Vector(settings["x"], settings["y"], settings["z"]), x_dir=x_dir.normalized(), z_dir=n)


def profile_sketch(settings):
    """Closed 2D profile drawn on the sketch plane: circle, rectangle, regular polygon or a
    freehand outline (points in the plane's x/y, mm)."""
    from build123d import Rectangle, RegularPolygon
    kind = settings.get("profile", "circle")
    if kind == "circle":
        return Circle(settings["diameter"] / 2)
    if kind == "rectangle":
        sketch = Rectangle(settings["width"], settings["length"])  # width along the plane's x
        corner = min(settings.get("corner", 0), settings["length"] / 2 - .01, settings["width"] / 2 - .01)
        return fillet(sketch.vertices(), corner) if corner > .05 else sketch
    if kind == "polygon":
        return RegularPolygon(settings["diameter"] / 2, max(3, int(round(settings["sides"]))))
    points = [tuple(p) for p in settings.get("points", [])]
    if len(points) < 3:
        raise ValueError("A freehand profile needs at least three points")
    try:
        face = make_face(Polyline(*points, close=True))
    except Exception as exc:
        raise ValueError("The freehand outline crosses itself; draw it again as one loop") from exc
    if not face.is_valid or face.area < .01:
        raise ValueError("The freehand outline crosses itself; draw it again as one loop")
    return face


def profile_feature(shape, settings):
    """Extrude a sketched profile out of the plane (adds material) or push it into the part
    (cuts), perpendicular to the plane, by the signed ``extrude`` distance in mm."""
    from build123d import extrude
    plane, sketch, amount = sketch_plane(settings), profile_sketch(settings), settings["extrude"]
    if settings.get("through", 0) >= .5 and (amount < 0 or settings.get("cut_out")):
        # Through all: farther than any point of the part, so the cut always comes out the far side.
        reach = 2 * shape.bounding_box().diagonal + 10
        amount = reach if amount > 0 else -reach
    if abs(amount) < .05:
        raise ValueError("Pull the profile out or push it in by at least 0.05 mm")
    if amount > 0 and settings.get("cut_out"):
        before = shape.volume
        result = shape - plane * extrude(sketch, amount=amount)
        if abs(result.volume - before) < 1e-6:
            raise ValueError("The cut reaches nothing on that side of the face; push it in to cut the part, or Extrude instead")
        return result
    if amount > 0:
        embed = min(.5, amount)  # overlap the face so the new material fuses
        before = len(shape.solids())
        result = shape + plane * Pos(0, 0, -embed) * extrude(sketch, amount=amount + embed)
        if len(result.solids()) > before:
            raise ValueError("The extrusion must start on the part; sketch on one of its faces")
        return result
    lead = .5  # start just outside the face so coplanar cuts stay robust
    before = shape.volume
    result = shape - plane * Pos(0, 0, lead) * extrude(sketch, amount=amount - lead)
    if abs(result.volume - before) < 1e-6:
        raise ValueError("The cut does not reach the part; line the plane up on it")
    return result


def make_profile(settings):
    """A new part from a sketched profile: the sketch plane is the part's XY plane and the
    profile is extruded up by ``height``."""
    from build123d import extrude
    return extrude(profile_sketch(settings), amount=settings["height"])


def make_sweep(path, settings):
    """Sweep a circle (``wire_diameter``) or rectangle (``profile_width`` x
    ``profile_height``) along a path drawn by hand (3D points, mm). Points closer than
    0.5 mm are merged; three or more make a smooth spline through them."""
    from build123d import Rectangle
    points = []
    for p in path:
        v = Vector(*p)
        if not points or (v - points[-1]).length > .5:
            points.append(v)
    if len(points) < 2:
        raise ValueError("Draw a longer path")
    curve = Spline(*points) if len(points) >= 3 else Polyline(*points)
    plane = Plane(origin=curve @ 0, z_dir=curve % 0)
    if settings.get("profile", "circle") == "rectangle":
        section = plane * Rectangle(settings["profile_width"], settings["profile_height"])
    else:
        section = plane * Circle(settings["wire_diameter"] / 2)
    shape = sweep(section, curve)
    if not shape.is_valid or not shape.solids():
        raise ValueError("The swept shape crosses itself; draw a smoother path or use a thinner profile")
    return shape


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


def make_loft(settings):
    """A new part lofted through two to eight closed sections, in order (mm, the part's frame).

    Each section lies in its own plane: ``origin``, ``normal`` and an in-plane ``x_dir`` (the
    plane's y is normal x x_dir, as in sketch_plane). Its outline is ``points`` (x, y) in that
    plane about the origin, or an exact circle of ``diameter`` centred on the origin when
    ``profile`` is "circle". Every outline is turned to run anticlockwise about the direction the
    loft travels and starts at the vertex nearest the first section's x direction, so a client
    may draw sections either way round (or on a plane facing back) without the sides twisting.
    ``ruled`` 1 gives straight sides between sections, 0 a smooth skin."""
    from math import atan2
    from build123d import Solid, Wire, Compound
    sections = settings["sections"]
    if not 2 <= len(sections) <= 8:
        raise ValueError("A loft needs two to eight sections")
    frames = []
    for s in sections:
        n = Vector(*s["normal"])
        if n.length < 1e-6:
            raise ValueError("A loft section has no plane direction; draw it again")
        n = n.normalized()
        x = Vector(*s.get("x_dir", (1, 0, 0)))
        x = x - n * x.dot(n)
        if x.length < 1e-6:
            x = (Vector(0, 0, 1) if abs(n.Z) < .9 else Vector(1, 0, 0)).cross(n)
        frames.append((Vector(*s["origin"]), x.normalized(), n))
    reference = frames[0][1]
    wires = []
    for i, (s, (origin, x, n)) in enumerate(zip(sections, frames)):
        travel = frames[min(len(frames) - 1, i + 1)][0] - frames[max(0, i - 1)][0]
        if travel.length < 1e-6:
            travel = frames[0][2]
        up = n if n.dot(travel) >= 0 else -n  # this section's normal, pointing along the loft
        start_dir = reference - up * reference.dot(up)
        start_dir = start_dir.normalized() if start_dir.length > 1e-6 else x
        if s.get("profile", "points") == "circle":
            radius = s.get("diameter", 0) / 2
            if radius < .25:
                raise ValueError("A round loft section needs a diameter of at least 0.5 mm")
            wires.append(Wire.make_circle(radius, Plane(origin=origin, x_dir=start_dir, z_dir=up)))
            continue
        y = n.cross(x)
        points = []
        for px, py in s.get("points", []):
            v = origin + x * px + y * py
            if not points or (v - points[-1]).length > .01:
                points.append(v)
        while len(points) > 3 and (points[-1] - points[0]).length <= .01:
            points.pop()
        if len(points) < 3:
            raise ValueError("Each loft section needs at least three distinct points")
        area = Vector(0, 0, 0)  # Newell: twice the area, along the outline's right-hand normal
        for k, p in enumerate(points):
            q = points[(k + 1) % len(points)]
            area += Vector((p.Y - q.Y) * (p.Z + q.Z), (p.Z - q.Z) * (p.X + q.X), (p.X - q.X) * (p.Y + q.Y))
        if area.length < .02:
            raise ValueError("A loft section has no area; draw a bigger outline")
        if area.dot(up) < 0:
            points.reverse()
        centre = Vector(0, 0, 0)
        for p in points:
            centre += p
        centre = centre * (1 / len(points))
        side = up.cross(start_dir)

        def bearing(p):
            d = p - centre
            a = atan2(d.dot(side), d.dot(start_dir))
            return abs(a) - (1e-6 if a >= 0 else 0)  # a vertex on each side of the reference: take the anticlockwise one
        first = min(range(len(points)), key=lambda k: bearing(points[k]))
        wires.append(Wire.make_polygon(points[first:] + points[:first], close=True))
    try:
        solid = Solid.make_loft(wires, bool(round(settings.get("ruled", 0))))
    except Exception as exc:
        raise ValueError("The sections could not be lofted; space the planes apart") from exc
    if not solid.is_valid or solid.volume <= 0:
        raise ValueError("The loft passes through itself; space the planes apart or line the sections up")
    return Part(Compound([solid.clean()]).wrapped)
