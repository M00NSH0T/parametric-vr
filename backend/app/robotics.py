"""Reviewable motor-part inference from static meshes. Never invent hidden rotors."""
import numpy as np
from fastapi import APIRouter, HTTPException
from pydantic import BaseModel
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
from .analysis import MeshInput, Plane

router = APIRouter(prefix="/robotics", tags=["Robotic assemblies"])


class SegmentRequest(BaseModel):
    mesh: MeshInput


def segment(mesh: MeshInput):
    source = np.asarray(mesh.vertices).reshape(-1, 3)
    vertices, inverse = np.unique(np.round(source, 8), axis=0, return_inverse=True)
    triangles = inverse[np.asarray(mesh.triangles).reshape(-1, 3)]
    edges = np.concatenate([triangles[:, [0, 1]], triangles[:, [1, 2]], triangles[:, [2, 0]]])
    graph = coo_matrix((np.ones(len(edges)), (edges[:, 0], edges[:, 1])), shape=(len(vertices), len(vertices)))
    _, labels = connected_components(graph, directed=False)
    components = []
    for label in np.unique(labels):
        faces = triangles[np.all(labels[triangles] == label, axis=1)]
        if len(faces)==0:
            continue  # unused vertices do not represent visible geometry
        if len(faces)<4:
            raise HTTPException(422,"A disconnected region has incomplete surface geometry. Repair/import separate parts before decomposition; no faces were discarded.")
        indices, remap = np.unique(faces, return_inverse=True)
        points = vertices[indices]
        covariance = np.cov((points - points.mean(axis=0)).T)
        values, directions = np.linalg.eigh(covariance)
        values = np.maximum(values, 1e-20)
        # A cylinder's two radial covariance eigenvalues are similar.
        candidates = [(abs(np.log(values[(i + 1) % 3] / values[(i + 2) % 3])), i) for i in range(3)]
        symmetry, axis_index = min(candidates)
        axis = directions[:, axis_index]
        if axis[np.argmax(np.abs(axis))] < 0:
            axis = -axis
        center = (points.min(axis=0) + points.max(axis=0)) / 2
        projection = (points - center) @ axis
        radial = points - center - projection[:, None] * axis
        radius = float(np.linalg.norm(radial, axis=1).max())
        length = float(np.ptp(projection))
        radial_variance = (values[(axis_index + 1) % 3] + values[(axis_index + 2) % 3]) / 2
        distinct_axis = min(1., abs(np.log(values[axis_index] / radial_variance)))
        components.append(dict(name=f"Component {len(components) + 1}", role="component", center=center.tolist(),
                               axis=axis.tolist(), confidence=float(min(.95, np.exp(-symmetry) * distinct_axis)), radius_m=radius, length_m=length,
                               mesh=dict(vertices=points.ravel().tolist(), triangles=remap.ravel().tolist())))
    components.sort(key=lambda c: c["radius_m"]**2 * c["length_m"], reverse=True)
    if len(components) < 2:
        return dict(components=components, requires_review=True, can_decouple=False,
                    message="One connected mesh region: hidden or fused rotor geometry cannot be recovered reliably. Supply separate parts, select a split plane, or add an explicit shaft proxy.")
    if len(components)>32:
        raise HTTPException(422,"More than 32 disconnected regions. Simplify or import a subassembly; no geometry has been discarded.")
    housing = components[0]; housing.update(role="housing", name="Housing — inferred, review")
    h_center, h_axis = np.array(housing["center"]), np.array(housing["axis"])
    scored = []
    for component in components[1:]:
        offset = np.array(component["center"]) - h_center
        radial_offset = np.linalg.norm(offset - np.dot(offset, h_axis) * h_axis)
        alignment = abs(np.dot(component["axis"], h_axis))
        score = alignment * component["confidence"] / (1 + radial_offset / max(housing["radius_m"], 1e-6))
        scored.append((score, component))
    score, rotor = max(scored, key=lambda pair: pair[0])
    rotor.update(role="rotor", name="Rotor / shaft — inferred, review", confidence=float(score))
    return dict(components=components, requires_review=True, can_decouple=True,
                message="Disconnected geometry separated. Review inferred housing, rotor and rotation axis before applying; geometry does not supply motor ratings or guarantee internal component identity.")


@router.post("/segment")
def infer(req: SegmentRequest):
    return segment(req.mesh)


class SplitRequest(SegmentRequest):
    plane: Plane


@router.post("/split")
def split(req: SplitRequest):
    import trimesh
    normal=np.asarray(req.plane.normal, dtype=float)
    if np.linalg.norm(normal)<1e-8:
        raise HTTPException(422,"Pick a split plane with a nonzero normal")
    normal/=np.linalg.norm(normal);origin=np.asarray(req.plane.point)
    mesh=trimesh.Trimesh(vertices=np.asarray(req.mesh.vertices).reshape(-1,3),
                         faces=np.asarray(req.mesh.triangles).reshape(-1,3),process=True)
    mesh.fix_normals(multibody=True)
    if not mesh.is_watertight:
        raise HTTPException(422,"Plane splitting needs a closed mesh; repair open edges first")
    try:
        rotor=mesh.slice_plane(origin,normal,cap=True,engine="earcut")
        housing=mesh.slice_plane(origin,-normal,cap=True,engine="earcut")
        if rotor is None or housing is None or not rotor.is_watertight or not housing.is_watertight or min(abs(rotor.volume),abs(housing.volume))<1e-15:
            raise ValueError("Plane does not split the solid into two closed volumes")
    except (ValueError, TypeError) as exc:
        raise HTTPException(422,"Choose a plane through the part interior that separates the intended moving region") from exc
    center=rotor.bounds.mean(axis=0)
    pivot=center-np.dot(center-origin,normal)*normal
    components=[]
    for role,part in (("housing",housing),("rotor",rotor)):
        components.append(dict(name=f"{role.title()} — user plane split",role=role,center=pivot.tolist(),axis=normal.tolist(),confidence=0,
                               mesh=dict(vertices=part.vertices.ravel().tolist(),triangles=part.faces.ravel().tolist())))
    return dict(components=components,requires_review=True,can_decouple=True,
                message="Two capped regions created from the chosen plane. Review moving/stationary roles and axis. This is an explicit geometry split, not recovery of hidden motor internals.")
