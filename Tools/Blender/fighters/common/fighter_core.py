"""
fighter_core.py - Shared high-craft mesh builder (bmesh + exact bone weights)
and PBR + HDR emission material generator (with JSON manifest for Unity URP import).
Coordinate space (Blender -> Unity FBX standard):
  Front = -Y, Back = +Y, Left = +X, Right = -X, Up = +Z, Ground = Z=0.
"""
import json
import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def rgb_lin(r, g, b):
    return (srgb_to_linear(r), srgb_to_linear(g), srgb_to_linear(b), 1.0)


def smooth_step(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3.0 - 2.0 * t)


def ellipse_ring(rx, ry, segs=24, squircle=0.0, front_bias=0.0, back_bias=0.0):
    """Returns 2D (x, y) contour points. y < 0 is front (-Y)."""
    pts = []
    for i in range(segs):
        a = (2.0 * math.pi * i) / segs
        ca, sa = math.cos(a), math.sin(a)
        if squircle > 0.0:
            p = 2.0 / (1.0 + squircle)
            sx = math.copysign(abs(ca) ** p, ca)
            sy = math.copysign(abs(sa) ** p, sa)
        else:
            sx, sy = ca, sa
        y = sy * ry
        if y < 0.0 and front_bias != 0.0:
            y *= (1.0 + front_bias)
        elif y > 0.0 and back_bias != 0.0:
            y *= (1.0 + back_bias)
        pts.append((sx * rx, y))
    return pts


def frame_from_dir(direction, hint_up=Vector((0.0, 0.0, 1.0))):
    u = direction.normalized()
    if abs(u.dot(hint_up)) > 0.96:
        hint_up = Vector((0.0, -1.0, 0.0))
    r = hint_up.cross(u).normalized()
    f = u.cross(r).normalized()
    return r, f, u


def _set_input(bsdf, name, value):
    sock = bsdf.inputs.get(name)
    if sock is not None:
        sock.default_value = value


def _add_micro_bump(nt, bsdf, scale=180.0, detail=6.0, strength=0.04, roughness_var=0.04, base_rough=0.35):
    tex_coord = nt.nodes.new('ShaderNodeTexCoord')
    noise = nt.nodes.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value = scale
    noise.inputs['Detail'].default_value = detail
    noise.inputs['Roughness'].default_value = 0.6

    bump = nt.nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = strength
    bump.inputs['Distance'].default_value = 0.0018

    nt.links.new(tex_coord.outputs['Object'], noise.inputs['Vector'])
    nt.links.new(noise.outputs['Fac'], bump.inputs['Height'])
    nt.links.new(bump.outputs['Normal'], bsdf.inputs['Normal'])

    if roughness_var > 0.0:
        mr = nt.nodes.new('ShaderNodeMapRange')
        mr.inputs['From Min'].default_value = 0.25
        mr.inputs['From Max'].default_value = 0.75
        mr.inputs['To Min'].default_value = max(0.05, base_rough - roughness_var)
        mr.inputs['To Max'].default_value = min(0.98, base_rough + roughness_var)
        nt.links.new(noise.outputs['Fac'], mr.inputs['Value'])
        nt.links.new(mr.outputs['Result'], bsdf.inputs['Roughness'])


def create_materials(prefix, specs):
    """
    Creates Blender Principled BSDF materials from a dict of specs and returns
    (materials_dict, unity_manifest_list).
    Each spec entry maps short key (e.g. 'ArmorMain') -> dict(color, metallic, roughness, ...).
    The Blender material name becomes '{prefix}_{short_key}'.
    """
    mats = {}
    manifest = []
    for key, s in specs.items():
        full_name = f"{prefix}_{key}"
        mat = bpy.data.materials.get(full_name)
        if mat is None:
            mat = bpy.data.materials.new(full_name)
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()

        out = nt.nodes.new('ShaderNodeOutputMaterial')
        bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
        nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])

        r, g, b = s['color']
        col = rgb_lin(r, g, b)
        metallic = float(s.get('metallic', 0.0))
        roughness = float(s.get('roughness', 0.4))

        _set_input(bsdf, 'Base Color', col)
        _set_input(bsdf, 'Metallic', metallic)
        _set_input(bsdf, 'Roughness', roughness)
        _set_input(bsdf, 'Coat Weight', float(s.get('coat', 0.0)))
        _set_input(bsdf, 'Coat Roughness', float(s.get('coat_rough', 0.2)))
        _set_input(bsdf, 'Sheen Weight', float(s.get('sheen', 0.0)))

        em_unity = [0.0, 0.0, 0.0]
        if 'emission' in s:
            er, eg, eb = s['emission']
            estr = float(s.get('emission_strength', 4.0))
            _set_input(bsdf, 'Emission Color', rgb_lin(er, eg, eb))
            _set_input(bsdf, 'Emission Strength', estr)
            # Calibrate HDR emission intensity for Unity URP Bloom
            u_str = float(s.get('unity_emission_mult', min(4.8, max(2.4, estr * 0.72))))
            em_unity = [round(er * u_str, 4), round(eg * u_str, 4), round(eb * u_str, 4)]
        elif 'bump' in s:
            scale, strength, rvar = s['bump']
            _add_micro_bump(nt, bsdf, scale=scale, strength=strength,
                            roughness_var=rvar, base_rough=roughness)

        mat.diffuse_color = col
        mats[key] = mat

        manifest.append({
            'name': full_name,
            'baseColor': [round(r, 4), round(g, 4), round(b, 4)],
            'metallic': round(metallic, 3),
            'smoothness': round(max(0.08, min(0.95, 1.0 - roughness)), 3),
            'emission': em_unity,
        })

    return mats, manifest


def write_materials_manifest(filepath, manifest):
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    with open(filepath, 'w', encoding='utf-8') as f:
        json.dump({'materials': manifest}, f, indent=2)


class CharacterBuilder:
    """
    Accumulates stylized organic & hard-surface parts with exact per-vertex bone weights.
    Uses clean smooth/flat shading per face.
    """
    def __init__(self, name, materials):
        self.name = name
        self.materials = materials
        self.mat_names = list(materials.keys())
        self.mat_index = {n: i for i, n in enumerate(self.mat_names)}
        self.bm = bmesh.new()
        self.vert_weights = []

    def _add_vert(self, co, weights):
        v = self.bm.verts.new(Vector(co))
        self.vert_weights.append(dict(weights))
        return v

    def _add_face(self, verts, mat_name, smooth=True):
        try:
            f = self.bm.faces.new(verts)
            f.material_index = self.mat_index[mat_name]
            f.smooth = smooth
            return f
        except ValueError:
            return None

    def add_loft(self, rings_3d, ring_weights, mat_name, cap_start=True, cap_end=True, smooth=True):
        n_rings = len(rings_3d)
        segs = len(rings_3d[0])
        v_rings = []
        for r_idx, ring in enumerate(rings_3d):
            w = ring_weights[r_idx]
            v_rings.append([self._add_vert(p, w) for p in ring])

        for r in range(n_rings - 1):
            r0, r1 = v_rings[r], v_rings[r + 1]
            for i in range(segs):
                j = (i + 1) % segs
                self._add_face([r0[i], r0[j], r1[j], r1[i]], mat_name, smooth=smooth)

        if cap_start:
            c = sum((v.co for v in v_rings[0]), Vector((0, 0, 0))) / segs
            vc = self._add_vert(c, ring_weights[0])
            for i in range(segs):
                j = (i + 1) % segs
                self._add_face([vc, v_rings[0][j], v_rings[0][i]], mat_name, smooth=smooth)

        if cap_end:
            c = sum((v.co for v in v_rings[-1]), Vector((0, 0, 0))) / segs
            vc = self._add_vert(c, ring_weights[-1])
            for i in range(segs):
                j = (i + 1) % segs
                self._add_face([vc, v_rings[-1][i], v_rings[-1][j]], mat_name, smooth=smooth)

    def add_limb_loft(self, p0, p1, stations, weights_fn, mat_name, segs=22,
                      hint_fwd=Vector((0.0, -1.0, 0.0)), cap_start=True, cap_end=True, smooth=True):
        axis = p1 - p0
        length = axis.length
        r_vec, f_vec, u_vec = frame_from_dir(axis, hint_fwd)
        if f_vec.dot(hint_fwd) < 0:
            f_vec = -f_vec
            r_vec = -r_vec

        rings = []
        rweights = []
        for st in stations:
            t, rx, ry = st[0], st[1], st[2]
            off_r = st[3] if len(st) > 3 else 0.0
            off_f = st[4] if len(st) > 4 else 0.0
            sq = st[5] if len(st) > 5 else 0.12
            center = p0 + u_vec * (t * length) + r_vec * off_r + f_vec * off_f
            pts2d = ellipse_ring(rx, ry, segs=segs, squircle=sq)
            ring = [center + r_vec * px + f_vec * py for (px, py) in pts2d]
            rings.append(ring)
            rweights.append(weights_fn(t))
        self.add_loft(rings, rweights, mat_name, cap_start=cap_start, cap_end=cap_end, smooth=smooth)

    def add_curved_plate(self, grid_outer, grid_inner, weights_grid, mat_name, smooth=True, edge_mat=None):
        nu = len(grid_outer)
        nv = len(grid_outer[0])
        is_const_w = isinstance(weights_grid, dict)
        emat = edge_mat or mat_name

        vo = [[None] * nv for _ in range(nu)]
        vi = [[None] * nv for _ in range(nu)]
        for i in range(nu):
            for j in range(nv):
                w = weights_grid if is_const_w else weights_grid[i][j]
                vo[i][j] = self._add_vert(grid_outer[i][j], w)
                vi[i][j] = self._add_vert(grid_inner[i][j], w)

        for i in range(nu - 1):
            for j in range(nv - 1):
                self._add_face([vo[i][j], vo[i + 1][j], vo[i + 1][j + 1], vo[i][j + 1]], mat_name, smooth=smooth)
                self._add_face([vi[i][j], vi[i][j + 1], vi[i + 1][j + 1], vi[i + 1][j]], mat_name, smooth=smooth)

        for i in range(nu - 1):
            self._add_face([vo[i][0], vi[i][0], vi[i + 1][0], vo[i + 1][0]], emat, smooth=False)
            self._add_face([vo[i + 1][nv - 1], vi[i + 1][nv - 1], vi[i][nv - 1], vo[i][nv - 1]], emat, smooth=False)
        for j in range(nv - 1):
            self._add_face([vo[0][j + 1], vi[0][j + 1], vi[0][j], vo[0][j]], emat, smooth=False)
            self._add_face([vo[nu - 1][j], vi[nu - 1][j], vi[nu - 1][j + 1], vo[nu - 1][j + 1]], emat, smooth=False)

    def add_beveled_box(self, center, size, rot_euler, weights, mat_name, bevel=0.008,
                        taper_top=(1.0, 1.0), taper_bot=(1.0, 1.0), smooth=True):
        hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
        rot = Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        xform = Matrix.Translation(Vector(center)) @ rot

        tmp = bmesh.new()
        bmesh.ops.create_cube(tmp, size=2.0)
        for v in tmp.verts:
            v.co.x *= hx
            v.co.y *= hy
            v.co.z *= hz
            if v.co.z > 0:
                v.co.x *= taper_top[0]
                v.co.y *= taper_top[1]
            else:
                v.co.x *= taper_bot[0]
                v.co.y *= taper_bot[1]
        if bevel > 0.0:
            bmesh.ops.bevel(
                tmp,
                geom=list(tmp.edges),
                offset=min(bevel, min(hx, hy, hz) * 0.45),
                segments=3,
                affect='EDGES',
                clamp_overlap=True,
            )
        bmesh.ops.transform(tmp, matrix=xform, verts=tmp.verts)
        self._merge_bmesh(tmp, weights, mat_name, smooth=smooth)
        tmp.free()

    def add_cylinder_part(self, p0, p1, r0, r1, weights, mat_name, segs=20, bevel=0.003, smooth=True):
        p0, p1 = Vector(p0), Vector(p1)
        axis = p1 - p0
        length = axis.length
        if length < 1e-5:
            return
        r_vec, f_vec, u_vec = frame_from_dir(axis)
        mid = (p0 + p1) * 0.5
        rot_m = Matrix((
            (r_vec.x, f_vec.x, u_vec.x, mid.x),
            (r_vec.y, f_vec.y, u_vec.y, mid.y),
            (r_vec.z, f_vec.z, u_vec.z, mid.z),
            (0.0, 0.0, 0.0, 1.0),
        ))
        tmp = bmesh.new()
        bmesh.ops.create_cone(
            tmp,
            cap_ends=True,
            cap_tris=False,
            segments=segs,
            radius1=r0,
            radius2=r1,
            depth=length,
        )
        if bevel > 0.0 and min(r0, r1) > 0.002:
            cap_edges = [e for e in tmp.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4]
            if cap_edges:
                bmesh.ops.bevel(tmp, geom=cap_edges, offset=min(bevel, min(r0, r1) * 0.35),
                                segments=2, affect='EDGES', clamp_overlap=True)
        bmesh.ops.transform(tmp, matrix=rot_m, verts=tmp.verts)
        self._merge_bmesh(tmp, weights, mat_name, smooth=smooth)
        tmp.free()

    def add_sphere_part(self, center, radii, rot_euler, weights, mat_name, segs=18, rings=12, smooth=True):
        rx, ry, rz = radii if isinstance(radii, (tuple, list)) else (radii, radii, radii)
        rot = Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        xform = Matrix.Translation(Vector(center)) @ rot
        tmp = bmesh.new()
        bmesh.ops.create_uvsphere(tmp, u_segments=segs, v_segments=rings, radius=1.0)
        for v in tmp.verts:
            v.co.x *= rx
            v.co.y *= ry
            v.co.z *= rz
        bmesh.ops.transform(tmp, matrix=xform, verts=tmp.verts)
        self._merge_bmesh(tmp, weights, mat_name, smooth=smooth)
        tmp.free()

    def add_crystal_part(self, center, radii, rot_euler, weights, mat_name, segs=6):
        """Sharp faceted crystal / diamond shard (great for Frost, Arcanus, Chronos, Valkyrie!)."""
        rx, ry, rz = radii
        rot = Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        xform = Matrix.Translation(Vector(center)) @ rot
        tmp = bmesh.new()
        top = tmp.verts.new(Vector((0, 0, rz)))
        bot = tmp.verts.new(Vector((0, 0, -rz * 0.7)))
        ring = []
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            ring.append(tmp.verts.new(Vector((math.cos(a) * rx, math.sin(a) * ry, 0.0))))
        for i in range(segs):
            j = (i + 1) % segs
            tmp.faces.new([top, ring[i], ring[j]])
            tmp.faces.new([bot, ring[j], ring[i]])
        bmesh.ops.transform(tmp, matrix=xform, verts=tmp.verts)
        self._merge_bmesh(tmp, weights, mat_name, smooth=False)
        tmp.free()

    def add_torus_ring(self, center, major_r, minor_r, rot_euler, weights, mat_name, major_segs=28, minor_segs=10, smooth=True):
        """Adds a clean sculpted ring / halo / collar."""
        rot = Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        xform = Matrix.Translation(Vector(center)) @ rot
        rings_3d = []
        for i in range(major_segs):
            a = 2.0 * math.pi * i / major_segs
            ca, sa = math.cos(a), math.sin(a)
            ring = []
            for j in range(minor_segs):
                b = 2.0 * math.pi * j / minor_segs
                cb, sb = math.cos(b), math.sin(b)
                r = major_r + minor_r * cb
                p = Vector((r * ca, r * sa, minor_r * sb))
                ring.append(xform @ p)
            rings_3d.append(ring)
        # Close loop cleanly
        v_rings = [[self._add_vert(p, weights) for p in ring] for ring in rings_3d]
        for i in range(major_segs):
            r0 = v_rings[i]
            r1 = v_rings[(i + 1) % major_segs]
            for j in range(minor_segs):
                k = (j + 1) % minor_segs
                self._add_face([r0[j], r0[k], r1[k], r1[j]], mat_name, smooth=smooth)

    def _merge_bmesh(self, tmp, weights, mat_name, smooth=True):
        vmap = {}
        for v in tmp.verts:
            nv = self._add_vert(v.co, weights)
            vmap[v] = nv
        for f in tmp.faces:
            self._add_face([vmap[v] for v in f.verts], mat_name, smooth=smooth)

    def build_object(self, armature_obj, collection):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)

        mesh = bpy.data.meshes.new(self.name + '_Mesh')
        self.bm.to_mesh(mesh)
        self.bm.free()

        for mname in self.mat_names:
            mesh.materials.append(self.materials[mname])

        obj = bpy.data.objects.new(self.name, mesh)
        collection.objects.link(obj)

        vg_cache = {}
        for v_idx, wdict in enumerate(self.vert_weights):
            tot = sum(wdict.values())
            if tot <= 1e-6:
                continue
            for bname, w in wdict.items():
                if w <= 1e-5:
                    continue
                vg = vg_cache.get(bname)
                if vg is None:
                    vg = obj.vertex_groups.new(name=bname)
                    vg_cache[bname] = vg
                vg.add([v_idx], w / tot, 'REPLACE')

        obj.parent = armature_obj
        mod = obj.modifiers.new(name='Armature', type='ARMATURE')
        mod.object = armature_obj
        mod.use_vertex_groups = True
        return obj


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=False)
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for m in list(bpy.data.meshes):
        bpy.data.meshes.remove(m)
    for l in list(bpy.data.lights):
        bpy.data.lights.remove(l)
    for c in list(bpy.data.cameras):
        bpy.data.cameras.remove(c)
    for mat in list(bpy.data.materials):
        bpy.data.materials.remove(mat)


def export_fighter_fbx(arm_obj, mesh_objs, export_fbx_path):
    """Exports Armature + Meshes with ALL NLA Actions baked cleanly for Unity."""
    os.makedirs(os.path.dirname(export_fbx_path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in [arm_obj] + list(mesh_objs):
        if o is None:
            continue
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj

    if arm_obj.animation_data:
        for tr in arm_obj.animation_data.nla_tracks:
            tr.mute = False

    bpy.ops.export_scene.fbx(
        filepath=export_fbx_path,
        use_selection=True,
        object_types={'ARMATURE', 'MESH'},
        use_mesh_modifiers=False,
        mesh_smooth_type='FACE',
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=False,
        axis_forward='-Z',
        axis_up='Y',
        primary_bone_axis='Y',
        secondary_bone_axis='X',
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.15,
        path_mode='AUTO',
    )

    if arm_obj.animation_data:
        for tr in arm_obj.animation_data.nla_tracks:
            tr.mute = True
