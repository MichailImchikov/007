"""
ronin_mesh.py - High-craft 3D cyber-samurai character mesh + Unity-Humanoid-ready Armature (v2 Polish).
Coordinate convention (Blender space -> Unity FBX standard):
  Front = -Y, Back = +Y, Left = +X, Right = -X, Up = +Z, Ground = Z=0.
"""
import math
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler


def _smooth_step(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3.0 - 2.0 * t)


def _ellipse_ring(rx, ry, segs=24, squircle=0.0, front_bias=0.0, back_bias=0.0):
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


def _frame_from_dir(direction, hint_up=Vector((0.0, 0.0, 1.0))):
    u = direction.normalized()
    if abs(u.dot(hint_up)) > 0.96:
        hint_up = Vector((0.0, -1.0, 0.0))
    r = hint_up.cross(u).normalized()
    f = u.cross(r).normalized()
    return r, f, u


class CharacterBuilder:
    """
    Accumulates stylized organic & hard-surface parts with exact per-vertex bone weights.
    Uses clean smooth/flat shading per face (no destructive global weighted-normal flattening).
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

    def add_limb_loft(self, p0, p1, stations, weights_fn, mat_name, segs=24,
                      hint_fwd=Vector((0.0, -1.0, 0.0)), cap_start=True, cap_end=True, smooth=True):
        axis = p1 - p0
        length = axis.length
        r_vec, f_vec, u_vec = _frame_from_dir(axis, hint_fwd)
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
            pts2d = _ellipse_ring(rx, ry, segs=segs, squircle=sq)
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
        axis = p1 - p0
        length = axis.length
        if length < 1e-5:
            return
        r_vec, f_vec, u_vec = _frame_from_dir(axis)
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
        if bevel > 0.0:
            cap_edges = [e for e in tmp.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4]
            if cap_edges:
                bmesh.ops.bevel(tmp, geom=cap_edges, offset=min(bevel, min(r0, r1) * 0.35),
                                segments=2, affect='EDGES', clamp_overlap=True)
        bmesh.ops.transform(tmp, matrix=rot_m, verts=tmp.verts)
        self._merge_bmesh(tmp, weights, mat_name, smooth=smooth)
        tmp.free()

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


# ==============================================================================
# Skeleton Joint Definitions (Heroic Proportions: muscular neck, athletic silhouette)
# ==============================================================================

def get_skeleton_joints():
    j = {
        'Root': Vector((0.0, 0.0, 0.0)),
        'Hips': Vector((0.0, 0.0, 0.95)),
        'Spine': Vector((0.0, 0.005, 1.11)),
        'Chest': Vector((0.0, 0.01, 1.33)),
        'Neck': Vector((0.0, 0.005, 1.46)),
        'Head': Vector((0.0, 0.0, 1.535)),     # Compact heroic neck-to-head placement!
        'HeadTop': Vector((0.0, 0.0, 1.78)),

        # Arms (A-pose)
        'Shoulder.L': Vector((0.072, 0.01, 1.40)),
        'UpperArm.L': Vector((0.212, 0.015, 1.395)),
        'LowerArm.L': Vector((0.425, 0.042, 1.215)),
        'Hand.L': Vector((0.618, -0.012, 1.055)),
        'Fingers.L': Vector((0.692, -0.025, 0.995)),
        'HandTip.L': Vector((0.758, -0.032, 0.945)),

        # Legs
        'UpperLeg.L': Vector((0.098, 0.005, 0.92)),
        'LowerLeg.L': Vector((0.106, -0.014, 0.51)),
        'Foot.L': Vector((0.112, 0.018, 0.105)),
        'Toes.L': Vector((0.114, -0.105, 0.028)),
        'ToeTip.L': Vector((0.115, -0.175, 0.020)),

        # Sleek flowing scarf chain (trails cleanly behind back from collar knot)
        'Scarf_0': Vector((0.0, 0.115, 1.44)),
        'Scarf_1': Vector((0.015, 0.25, 1.36)),
        'Scarf_2': Vector((0.035, 0.41, 1.25)),
        'Scarf_3': Vector((0.055, 0.57, 1.13)),
        'Scarf_4': Vector((0.070, 0.72, 1.02)),
        'Scarf_End': Vector((0.082, 0.88, 0.91)),

        # Left-hip scabbard (Saya)
        'Scabbard': Vector((0.175, 0.03, 0.93)),
        'ScabbardEnd': Vector((0.215, 0.52, 0.72)),
    }

    for key in list(j.keys()):
        if key.endswith('.L'):
            rkey = key[:-2] + '.R'
            v = j[key]
            j[rkey] = Vector((-v.x, v.y, v.z))

    # Right hand katana socket centered snugly inside the clenched palm!
    palm_r = j['Hand.R'].lerp(j['Fingers.R'], 0.55) + Vector((0.0, -0.014, -0.018))
    j['Weapon_R'] = palm_r
    j['Weapon_R_Tip'] = palm_r + Vector((-0.04, -0.58, 0.12))

    j['Tasset_F'] = Vector((0.0, -0.125, 0.945))
    j['Tasset_F_End'] = Vector((0.0, -0.155, 0.72))
    j['Tasset_B'] = Vector((0.0, 0.125, 0.945))
    j['Tasset_B_End'] = Vector((0.0, 0.165, 0.71))
    j['Tasset_L'] = Vector((0.160, 0.0, 0.945))
    j['Tasset_L_End'] = Vector((0.190, 0.0, 0.72))
    j['Tasset_R'] = Vector((-0.160, 0.0, 0.945))
    j['Tasset_R_End'] = Vector((-0.190, 0.0, 0.72))

    return j


def build_armature(joints, collection):
    arm_data = bpy.data.armatures.new('Ronin_Armature_Data')
    arm_data.display_type = 'OCTAHEDRAL'
    arm_obj = bpy.data.objects.new('Ronin_Armature', arm_data)
    collection.objects.link(arm_obj)

    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_data.edit_bones

    def add_bone(name, head, tail, parent=None, connected=False, roll_target=None):
        b = eb.new(name)
        b.head = Vector(head)
        b.tail = Vector(tail)
        if parent is not None:
            b.parent = eb[parent]
            b.use_connect = connected
        b.align_roll(Vector(roll_target if roll_target is not None else (0.0, -1.0, 0.0)))
        return b

    add_bone('Root', joints['Root'], joints['Root'] + Vector((0, 0, 0.20)), None, False, (0, -1, 0))
    add_bone('Hips', joints['Hips'], joints['Spine'], 'Root', False, (0, -1, 0))
    add_bone('Spine', joints['Spine'], joints['Chest'], 'Hips', True, (0, -1, 0))
    add_bone('Chest', joints['Chest'], joints['Neck'], 'Spine', True, (0, -1, 0))
    add_bone('Neck', joints['Neck'], joints['Head'], 'Chest', True, (0, -1, 0))
    add_bone('Head', joints['Head'], joints['HeadTop'], 'Neck', True, (0, -1, 0))

    for s in ('L', 'R'):
        add_bone(f'Shoulder.{s}', joints[f'Shoulder.{s}'], joints[f'UpperArm.{s}'], 'Chest', False, (0, -1, 0))
        add_bone(f'UpperArm.{s}', joints[f'UpperArm.{s}'], joints[f'LowerArm.{s}'], f'Shoulder.{s}', True, (0, -1, 0))
        add_bone(f'LowerArm.{s}', joints[f'LowerArm.{s}'], joints[f'Hand.{s}'], f'UpperArm.{s}', True, (0, -1, 0))
        add_bone(f'Hand.{s}', joints[f'Hand.{s}'], joints[f'Fingers.{s}'], f'LowerArm.{s}', True, (0, -1, 0))
        add_bone(f'Fingers.{s}', joints[f'Fingers.{s}'], joints[f'HandTip.{s}'], f'Hand.{s}', True, (0, -1, 0))

    add_bone('Weapon_R', joints['Weapon_R'], joints['Weapon_R_Tip'], 'Hand.R', False, (0, 0, 1))

    for s in ('L', 'R'):
        add_bone(f'UpperLeg.{s}', joints[f'UpperLeg.{s}'], joints[f'LowerLeg.{s}'], 'Hips', False, (0, -1, 0))
        add_bone(f'LowerLeg.{s}', joints[f'LowerLeg.{s}'], joints[f'Foot.{s}'], f'UpperLeg.{s}', True, (0, -1, 0))
        add_bone(f'Foot.{s}', joints[f'Foot.{s}'], joints[f'Toes.{s}'], f'LowerLeg.{s}', True, (0, 0, 1))
        add_bone(f'Toes.{s}', joints[f'Toes.{s}'], joints[f'ToeTip.{s}'], f'Foot.{s}', True, (0, 0, 1))

    add_bone('Scarf_0', joints['Scarf_0'], joints['Scarf_1'], 'Chest', False, (0, 0, 1))
    add_bone('Scarf_1', joints['Scarf_1'], joints['Scarf_2'], 'Scarf_0', True, (0, 0, 1))
    add_bone('Scarf_2', joints['Scarf_2'], joints['Scarf_3'], 'Scarf_1', True, (0, 0, 1))
    add_bone('Scarf_3', joints['Scarf_3'], joints['Scarf_4'], 'Scarf_2', True, (0, 0, 1))
    add_bone('Scarf_4', joints['Scarf_4'], joints['Scarf_End'], 'Scarf_3', True, (0, 0, 1))

    add_bone('Scabbard', joints['Scabbard'], joints['ScabbardEnd'], 'Hips', False, (0, 0, 1))
    add_bone('Tasset_F', joints['Tasset_F'], joints['Tasset_F_End'], 'Hips', False, (0, -1, 0))
    add_bone('Tasset_B', joints['Tasset_B'], joints['Tasset_B_End'], 'Hips', False, (0, 1, 0))
    add_bone('Tasset_L', joints['Tasset_L'], joints['Tasset_L_End'], 'Hips', False, (1, 0, 0))
    add_bone('Tasset_R', joints['Tasset_R'], joints['Tasset_R_End'], 'Hips', False, (-1, 0, 0))

    bpy.ops.object.mode_set(mode='OBJECT')
    for pb in arm_obj.pose.bones:
        pb.rotation_mode = 'QUATERNION'
    return arm_obj


# ==============================================================================
# Sculpted Cyber-Samurai Body, Armor, Kabuto, Scarf & Katana (v2 Polished)
# ==============================================================================

def _build_torso_and_armor(cb, j):
    """Builds smooth athletic torso + tight sculpted samurai cuirass + draped cowl + obi + tassets."""
    torso_stations = [
        (0.860, 0.108, 0.092, 0.010, 0.14, {'Hips': 1.0}),
        (0.920, 0.150, 0.110, 0.008, 0.14, {'Hips': 1.0}),
        (0.985, 0.154, 0.110, 0.005, 0.14, {'Hips': 0.85, 'Spine': 0.15}),
        (1.055, 0.138, 0.102, 0.005, 0.16, {'Hips': 0.30, 'Spine': 0.70}),
        (1.135, 0.152, 0.110, 0.005, 0.16, {'Spine': 0.85, 'Chest': 0.15}),
        (1.225, 0.184, 0.124, 0.004, 0.18, {'Spine': 0.25, 'Chest': 0.75}),
        (1.320, 0.212, 0.132, 0.002, 0.18, {'Chest': 1.0}),
        (1.395, 0.200, 0.118, 0.006, 0.16, {'Chest': 0.92, 'Neck': 0.08}),
        (1.445, 0.135, 0.094, 0.008, 0.10, {'Chest': 0.65, 'Neck': 0.35}),  # strong traps!
        (1.485, 0.082, 0.078, 0.006, 0.06, {'Neck': 0.85, 'Chest': 0.15}),  # thick muscular cyber-neck
        (1.545, 0.072, 0.072, 0.003, 0.04, {'Neck': 0.30, 'Head': 0.70}),
    ]
    rings, rweights = [], []
    segs = 28
    for z, rx, ry, yoff, sq, w in torso_stations:
        pts = _ellipse_ring(rx, ry, segs=segs, squircle=sq, front_bias=0.06, back_bias=-0.04)
        rings.append([Vector((px, py + yoff, z)) for (px, py) in pts])
        rweights.append(w)
    cb.add_loft(rings, rweights, 'Ronin_Undersuit', cap_start=True, cap_end=True, smooth=True)

    # Ribbed dark titanium neck seal rings (fills neck area with crisp cyber-samurai detail)
    for k, zn in enumerate([1.485, 1.508, 1.530]):
        cb.add_cylinder_part(
            Vector((0, 0.005, zn - 0.007)), Vector((0, 0.005, zn + 0.007)),
            0.082 - k * 0.003, 0.080 - k * 0.003,
            {'Neck': 0.75, 'Head': 0.25} if k > 0 else {'Neck': 0.8, 'Chest': 0.2},
            'Ronin_MetalTrim' if k == 1 else 'Ronin_ArmorDark', segs=24, bevel=0.002
        )

    # Helper to conform plates snugly to the actual torso contour at any Z!
    def _torso_radii(z):
        t = max(0.0, min(1.0, (z - 1.02) / 0.38))
        rx = 0.142 + 0.074 * _smooth_step(t)
        ry = 0.106 + 0.032 * math.sin(t * math.pi * 0.85)
        return rx, ry

    def _curved_torso_plate(z_vals, ang_vals, r_scale, thick, y_shift, w_dict, mat, edge_mat=None, ridge_amt=0.010):
        go, gi = [], []
        for iz, z in enumerate(z_vals):
            t = iz / max(1, len(z_vals) - 1)
            rx_base, ry_base = _torso_radii(z)
            rx = rx_base * r_scale
            ry = ry_base * r_scale
            row_o, row_i = [], []
            for a in ang_vals:
                nx, ny = math.sin(a), -math.cos(a)
                ridge = ridge_amt * max(0.0, math.cos(a * 1.8)) * math.sin(t * math.pi)
                px = nx * (rx + ridge * 0.3)
                py = ny * (ry + ridge) + y_shift
                row_o.append(Vector((px, py, z)))
                row_i.append(Vector((px - nx * thick, py - ny * thick, z)))
            go.append(row_o)
            gi.append(row_i)
        cb.add_curved_plate(go, gi, w_dict, mat, smooth=True, edge_mat=edge_mat)

    # Upper Chest Main Cuirass (smooth contoured shell hugging torso!)
    angs_front = [math.radians(a) for a in (-78, -60, -40, -20, -8, 0, 8, 20, 40, 60, 78)]
    _curved_torso_plate([1.19, 1.26, 1.33, 1.40], angs_front, 1.045, 0.015, 0.002,
                        {'Chest': 1.0}, 'Ronin_ArmorDark', edge_mat='Ronin_MetalTrim', ridge_amt=0.012)

    # Twin sculpted lacquered crimson pectoral plates
    for sign in (-1, 1):
        angs_pec = [math.radians(sign * a) for a in (10, 22, 36, 52, 64)]
        if sign < 0:
            angs_pec.reverse()
        _curved_torso_plate([1.24, 1.31, 1.385], angs_pec, 1.095, 0.012, -0.004,
                            {'Chest': 1.0}, 'Ronin_ArmorCrimson', edge_mat='Ronin_MetalTrim', ridge_amt=0.008)

    # Glowing electric cyan cyber-core vertical slit on sternum + brushed metal bevel frame
    cb.add_beveled_box(
        center=(0.0, -0.148, 1.315),
        size=(0.016, 0.016, 0.112),
        rot_euler=(math.radians(-6), 0, 0),
        weights={'Chest': 1.0},
        mat_name='Ronin_GlowCyan',
        bevel=0.003,
        taper_top=(1.35, 1.0),
        taper_bot=(0.55, 1.0),
    )
    for sign in (-1, 1):
        cb.add_beveled_box(
            center=(sign * 0.017, -0.145, 1.315),
            size=(0.011, 0.016, 0.128),
            rot_euler=(math.radians(-6), 0, sign * math.radians(4)),
            weights={'Chest': 1.0},
            mat_name='Ronin_MetalTrim',
            bevel=0.002,
        )

    # Snug, form-fitting segmented abdomen armor (NO protruding side fins!)
    angs_abs = [math.radians(a) for a in (-52, -34, -16, 0, 16, 34, 52)]
    for k, (z0, z1, sc, w) in enumerate([
        (1.132, 1.186, 1.035, {'Chest': 0.55, 'Spine': 0.45}),
        (1.076, 1.126, 1.030, {'Spine': 0.85, 'Chest': 0.15}),
        (1.020, 1.070, 1.030, {'Spine': 0.55, 'Hips': 0.45}),
    ]):
        _curved_torso_plate([z0, z1], angs_abs, sc, 0.012, 0.003,
                            w, 'Ronin_ArmorDark' if k != 1 else 'Ronin_MetalTrim',
                            edge_mat='Ronin_MetalTrim', ridge_amt=0.004)

    # Upper back armor carapace + cyber spine fins
    angs_back = [math.radians(a) for a in (110, 132, 156, 180, 204, 228, 250)]
    _curved_torso_plate([1.17, 1.26, 1.35, 1.42], angs_back, 1.045, 0.016, 0.006,
                        {'Chest': 1.0}, 'Ronin_ArmorDark', edge_mat='Ronin_MetalTrim', ridge_amt=0.008)
    for iz, (zc, sx, sz) in enumerate([(1.34, 0.092, 0.082), (1.24, 0.076, 0.072), (1.15, 0.058, 0.062)]):
        w = {'Chest': 1.0} if iz < 2 else {'Spine': 0.7, 'Chest': 0.3}
        cb.add_beveled_box(
            center=(0.0, 0.146 - iz * 0.008, zc),
            size=(sx, 0.034, sz),
            rot_euler=(math.radians(8), 0, 0),
            weights=w,
            mat_name='Ronin_MetalTrim' if iz == 0 else 'Ronin_ArmorDark',
            bevel=0.005,
            taper_top=(1.1, 0.85),
            taper_bot=(0.85, 1.0),
        )
    cb.add_beveled_box(
        center=(0.0, 0.166, 1.345),
        size=(0.013, 0.010, 0.072),
        rot_euler=(math.radians(8), 0, 0),
        weights={'Chest': 1.0},
        mat_name='Ronin_GlowCyan',
        bevel=0.002,
    )

    # Draped Soft Multi-Fold Crimson Scarf Cowl wrapping snugly around neck & upper chest!
    cowl_stations = [
        (1.385, 0.148, 0.132, 0.004, -0.022),  # front draped V-fold over collarbone
        (1.415, 0.134, 0.120, 0.006, -0.010),
        (1.448, 0.118, 0.108, 0.008,  0.000),
        (1.478, 0.114, 0.104, 0.008,  0.004),
        (1.500, 0.100, 0.094, 0.008,  0.000),
    ]
    rings_col, rw_col = [], []
    for k, (z, rx, ry, yoff, front_dip) in enumerate(cowl_stations):
        pts = _ellipse_ring(rx, ry, segs=28, squircle=0.14)
        ring = []
        for idx_p, (px, py) in enumerate(pts):
            # Soft cloth ripple + natural V-drape in front
            ripple = 0.005 * math.sin(idx_p * 0.9 + k * 1.1)
            dip = front_dip * max(0.0, -py / max(0.01, ry)) ** 1.4
            ring.append(Vector((px * (1.0 + ripple), py * (1.0 + ripple) + yoff, z + dip)))
        rings_col.append(ring)
        rw_col.append({'Chest': 0.88, 'Neck': 0.12} if k < 3 else {'Chest': 0.55, 'Neck': 0.45})
    cb.add_loft(rings_col, rw_col, 'Ronin_ClothCrimson', cap_start=True, cap_end=True, smooth=True)

    # Wrapped Deep Crimson Obi Sash + Metallic Cyber Buckle
    rings_obi, rw_obi = [], []
    for z, rx, ry in [(0.935, 0.162, 0.120), (0.975, 0.166, 0.124), (1.015, 0.158, 0.118)]:
        pts = _ellipse_ring(rx, ry, segs=26, squircle=0.22)
        rings_obi.append([Vector((px, py + 0.005, z)) for (px, py) in pts])
        rw_obi.append({'Hips': 0.85, 'Spine': 0.15})
    cb.add_loft(rings_obi, rw_obi, 'Ronin_ClothCrimson', cap_start=True, cap_end=True, smooth=True)

    cb.add_beveled_box(
        center=(0.0, -0.130, 0.975),
        size=(0.074, 0.024, 0.052),
        rot_euler=(0, 0, 0),
        weights={'Hips': 0.9, 'Spine': 0.1},
        mat_name='Ronin_MetalTrim',
        bevel=0.005,
    )
    cb.add_beveled_box(
        center=(0.0, -0.142, 0.975),
        size=(0.032, 0.008, 0.022),
        rot_euler=(0, 0, 0),
        weights={'Hips': 0.9, 'Spine': 0.1},
        mat_name='Ronin_GoldAccent',
        bevel=0.002,
    )

    # Kusazuri (4 Hinged Layered Samurai Waist Tassets)
    for bname, y_sign in [('Tasset_F', -1.0), ('Tasset_B', 1.0)]:
        for tier in range(3):
            zc = 0.91 - tier * 0.068
            yc = y_sign * (0.126 + tier * 0.011)
            w_plate = 0.134 + tier * 0.014
            mat = 'Ronin_ArmorCrimson' if tier == 2 else 'Ronin_ArmorDark'
            cb.add_beveled_box(
                center=(0.0, yc, zc),
                size=(w_plate, 0.016, 0.064),
                rot_euler=(y_sign * math.radians(-10), 0, 0),
                weights={bname: 1.0},
                mat_name=mat,
                bevel=0.004,
                taper_top=(0.90, 0.9),
                taper_bot=(1.08, 1.0),
            )
    for bname, x_sign in [('Tasset_L', 1.0), ('Tasset_R', -1.0)]:
        for tier in range(3):
            zc = 0.915 - tier * 0.068
            xc = x_sign * (0.166 + tier * 0.012)
            d_plate = 0.152 + tier * 0.014
            mat = 'Ronin_ArmorCrimson' if tier == 0 else 'Ronin_ArmorDark'
            cb.add_beveled_box(
                center=(xc, 0.005, zc),
                size=(0.016, d_plate, 0.066),
                rot_euler=(0, x_sign * math.radians(-11), 0),
                weights={bname: 1.0},
                mat_name=mat,
                bevel=0.004,
                taper_top=(0.9, 0.92),
                taper_bot=(1.0, 1.08),
            )


def _build_head_and_kabuto(cb, j):
    """Sculpts fierce cyber-samurai Kabuto helmet, recessed V-visor, sculpted Oni mempo & smooth crescent horns."""
    w = {'Head': 1.0}
    hc = Vector((0.0, -0.005, 1.635))  # compact heroic head placement!

    # 1. Smooth inner skull / helmet under-shell
    head_rings = []
    segs = 28
    profile = [
        (-0.105, 0.058, 0.064, -0.008),
        (-0.072, 0.076, 0.090, -0.010),
        (-0.025, 0.088, 0.104, -0.006),
        (0.025,  0.095, 0.110, -0.002),
        (0.078,  0.096, 0.110,  0.004),
        (0.118,  0.074, 0.086,  0.008),
        (0.138,  0.036, 0.044,  0.008),
    ]
    for dz, rx, ry, yoff in profile:
        pts = _ellipse_ring(rx, ry, segs=segs, squircle=0.10, front_bias=0.05)
        head_rings.append([Vector((px, py + yoff, hc.z + dz)) for (px, py) in pts])
    cb.add_loft(head_rings, [w] * len(head_rings), 'Ronin_Undersuit', cap_start=True, cap_end=True, smooth=True)

    # 2. Sculpted Aggressive Cyber-Oni Mempo Jaw Mask (contoured sharp chin prow + swept metallic cheek armor)
    go, gi = [], []
    angs_mask = [math.radians(a) for a in (-76, -56, -36, -18, 0, 18, 36, 56, 76)]
    z_mask = [hc.z - 0.106, hc.z - 0.076, hc.z - 0.042, hc.z - 0.006]
    for iz, z in enumerate(z_mask):
        t = iz / (len(z_mask) - 1)
        rx = 0.066 + 0.032 * t
        ry = 0.092 + 0.022 * math.sin(t * math.pi * 0.78)
        ro, ri = [], []
        for a in angs_mask:
            nx, ny = math.sin(a), -math.cos(a)
            # Aggressive pointed chin prow + sleek samurai nose bridge
            prow = 0.022 * (1.0 - abs(a) / math.radians(80)) ** 1.4 * (0.65 + 0.35 * (1.0 - t))
            px = nx * rx
            py = ny * (ry + prow) - 0.010
            # Sleek V-cut framing the lower edge of the visor
            z_mod = z
            if iz == len(z_mask) - 1:
                z_mod += 0.012 * abs(a) / math.radians(76) - 0.006 * math.cos(a * 1.5)
            ro.append(Vector((px, py, z_mod)))
            ri.append(Vector((px - nx * 0.012, py - ny * 0.012, z_mod)))
        go.append(ro)
        gi.append(ri)
    cb.add_curved_plate(go, gi, w, 'Ronin_ArmorDark', smooth=True, edge_mat='Ronin_MetalTrim')

    # Swept crimson Oni fang/cheek-vent fins hugging the mempo contour
    for sign in (-1, 1):
        cb.add_beveled_box(
            center=(sign * 0.056, -0.092, hc.z - 0.052),
            size=(0.046, 0.014, 0.022),
            rot_euler=(math.radians(14), sign * math.radians(-18), sign * math.radians(36)),
            weights=w,
            mat_name='Ronin_ArmorCrimson',
            bevel=0.003,
            taper_top=(1.15, 0.8),
            taper_bot=(0.75, 1.0),
        )
    # Brushed titanium breather slats at chin center
    for k in range(2):
        cb.add_beveled_box(
            center=(0.0, -0.114 + k * 0.002, hc.z - 0.068 + k * 0.018),
            size=(0.040 - k * 0.006, 0.010, 0.009),
            rot_euler=(math.radians(14), 0, 0),
            weights=w,
            mat_name='Ronin_MetalTrim',
            bevel=0.002,
        )

    # 3. Recessed Sleek Predatory V-Slit Glowing Cyan Visor (tucked under armored brow!)
    go, gi = [], []
    angs_vis = [math.radians(a) for a in (-68, -46, -24, -10, 0, 10, 24, 46, 68)]
    for iz, dz in enumerate([0.002, 0.012, 0.023]):
        ro, ri = [], []
        for a in angs_vis:
            nx, ny = math.sin(a), -math.cos(a)
            # Fierce predatory downward V-angle at nose bridge!
            v_drop = -0.015 * math.cos(a * 1.25)
            rx, ry = 0.094, 0.111
            px = nx * rx
            py = ny * (ry + 0.007 * math.cos(a)) - 0.006
            zv = hc.z + dz + v_drop
            ro.append(Vector((px, py, zv)))
            ri.append(Vector((px - nx * 0.008, py - ny * 0.008, zv)))
        go.append(ro)
        gi.append(ri)
    cb.add_curved_plate(go, gi, w, 'Ronin_GlowCyan', smooth=True)

    # 4. Sculpted Kabuto Helmet Dome (Hachi) with aggressive overhanging visor brow (Mabizashi)
    dome_rings = []
    dome_prof = [
        (0.020, 0.112, 0.128, -0.012, 0.18),  # overhanging sharp brow brim
        (0.048, 0.114, 0.130,  0.000, 0.16),
        (0.086, 0.106, 0.120,  0.005, 0.12),
        (0.122, 0.085, 0.097,  0.008, 0.08),
        (0.148, 0.048, 0.056,  0.008, 0.06),
        (0.160, 0.016, 0.020,  0.008, 0.04),
    ]
    for dz, rx, ry, yoff, sq in dome_prof:
        pts = _ellipse_ring(rx, ry, segs=32, squircle=sq, front_bias=0.10, back_bias=0.05)
        ring = []
        for px, py in pts:
            brow_dip = 0.0
            if dz < 0.038 and py < 0:
                brow_dip = -0.022 * max(0.0, -py / ry) ** 1.35
            ring.append(Vector((px, py + yoff, hc.z + dz + brow_dip)))
        dome_rings.append(ring)
    cb.add_loft(dome_rings, [w] * len(dome_rings), 'Ronin_ArmorDark', cap_start=True, cap_end=True, smooth=True)

    # Sleek crimson lacquered crown ridge fin
    cb.add_beveled_box(
        center=(0.0, 0.006, hc.z + 0.148),
        size=(0.022, 0.180, 0.030),
        rot_euler=(math.radians(-6), 0, 0),
        weights=w,
        mat_name='Ronin_ArmorCrimson',
        bevel=0.006,
        taper_top=(0.50, 0.80),
        taper_bot=(1.0, 1.0),
    )

    # 5. Shikoro (3 Layered Flaring Samurai Neck-Guard Armor Tiers wrapping back & sides of helmet!)
    angs_sh = [math.radians(a) for a in (66, 88, 112, 136, 158, 180, 202, 224, 248, 272, 294)]
    for tier in range(3):
        z_top = hc.z + 0.024 - tier * 0.032
        z_bot = z_top - 0.035
        r_top = 0.110 + tier * 0.016
        r_bot = r_top + 0.018
        go, gi = [], []
        for z_v, rad in [(z_top, r_top), (z_bot, r_bot)]:
            ro, ri = [], []
            for a in angs_sh:
                nx, ny = math.sin(a), -math.cos(a)
                px = nx * (rad * 1.04)
                py = ny * (rad * 1.10) + 0.008
                ro.append(Vector((px, py, z_v)))
                ri.append(Vector((px - nx * 0.010, py - ny * 0.010, z_v)))
            go.append(ro)
            gi.append(ri)
        mat = 'Ronin_ArmorCrimson' if tier == 2 else 'Ronin_ArmorDark'
        cb.add_curved_plate(go, gi, w, mat, smooth=True, edge_mat='Ronin_MetalTrim')

    # Side ear cyber-pods (fukigaeshi) with subtle cyan status slit
    for sign in (-1, 1):
        cb.add_beveled_box(
            center=(sign * 0.108, -0.016, hc.z + 0.008),
            size=(0.024, 0.056, 0.066),
            rot_euler=(math.radians(10), sign * math.radians(14), sign * math.radians(-12)),
            weights=w,
            mat_name='Ronin_MetalTrim',
            bevel=0.005,
        )
        cb.add_beveled_box(
            center=(sign * 0.120, -0.020, hc.z + 0.008),
            size=(0.007, 0.012, 0.032),
            rot_euler=(math.radians(10), sign * math.radians(14), sign * math.radians(-12)),
            weights=w,
            mat_name='Ronin_GlowCyan',
            bevel=0.002,
        )

    # 6. Smooth Swept Crescent Kuwagata V-Crest (12-segment sleek curved golden blades!)
    cb.add_beveled_box(
        center=(0.0, -0.130, hc.z + 0.054),
        size=(0.044, 0.022, 0.044),
        rot_euler=(math.radians(-16), 0, math.radians(45)),
        weights=w,
        mat_name='Ronin_ArmorCrimson',
        bevel=0.004,
    )
    cb.add_beveled_box(
        center=(0.0, -0.140, hc.z + 0.054),
        size=(0.022, 0.010, 0.022),
        rot_euler=(math.radians(-16), 0, math.radians(45)),
        weights=w,
        mat_name='Ronin_GoldAccent',
        bevel=0.002,
    )
    for sign in (-1, 1):
        horn_rings = []
        n_h = 12
        for k in range(n_h):
            t = k / (n_h - 1)
            # Graceful samurai crescent sweep: flares out then curves cleanly upward to razor tip
            hx = 0.014 + 0.155 * math.sin(t * math.pi * 0.62)
            hy = -0.132 + 0.068 * (t ** 1.35)
            hz = 0.055 + 0.255 * (t ** 1.25)
            w_rad = (0.015 + 0.009 * math.sin(t * math.pi * 0.75)) * (1.0 - 0.88 * (t ** 2.2))
            t_rad = 0.007 * (1.0 - 0.75 * t)
            c = Vector((sign * hx, hy, hc.z + hz))
            ring = [
                c + Vector((sign * -w_rad * 0.35, -t_rad, 0.0)),
                c + Vector((sign * w_rad, 0.0, -w_rad * 0.35)),
                c + Vector((sign * -w_rad * 0.35, t_rad, 0.0)),
                c + Vector((sign * -w_rad * 0.65, 0.0, w_rad * 0.45)),
            ]
            if sign < 0:
                ring.reverse()
            horn_rings.append(ring)
        cb.add_loft(horn_rings, [w] * n_h, 'Ronin_GoldAccent', cap_start=True, cap_end=True, smooth=False)


def _build_arms_and_pauldrons(cb, j):
    """Builds smooth athletic arms, layered Sode pauldrons, elbow caps, Kote gauntlets & sculpted hands."""
    for s, sign in [('L', 1.0), ('R', -1.0)]:
        ua = j[f'UpperArm.{s}']
        la = j[f'LowerArm.{s}']
        ha = j[f'Hand.{s}']
        fg = j[f'Fingers.{s}']
        ht = j[f'HandTip.{s}']

        b_sh, b_ua, b_la, b_ha, b_fg = f'Shoulder.{s}', f'UpperArm.{s}', f'LowerArm.{s}', f'Hand.{s}', f'Fingers.{s}'

        # 1. Smooth anatomical upper arm (rounded deltoid & sculpted bicep/tricep)
        ua_stations = [
            (0.00, 0.066, 0.068, 0.0, 0.0, 0.06),
            (0.24, 0.062, 0.064, 0.0, 0.0, 0.08),
            (0.55, 0.056, 0.058, 0.0, -0.005, 0.08),
            (0.85, 0.047, 0.049, 0.0, 0.0, 0.08),
            (1.00, 0.044, 0.046, 0.0, 0.0, 0.06),
        ]
        def _ua_w(t, b_sh=b_sh, b_ua=b_ua, b_la=b_la):
            if t < 0.20:
                k = t / 0.20
                return {b_sh: 0.35 * (1 - k), 'Chest': 0.25 * (1 - k), b_ua: 0.40 + 0.60 * k}
            if t > 0.85:
                k = (t - 0.85) / 0.15
                return {b_ua: 1.0 - 0.35 * k, b_la: 0.35 * k}
            return {b_ua: 1.0}
        cb.add_limb_loft(ua, la, ua_stations, _ua_w, 'Ronin_Undersuit', segs=24, smooth=True)

        # 2. Layered Samurai Sode Pauldrons (3 curved lamellar plates wrapping outer shoulder)
        arm_dir = (la - ua).normalized()
        r_v, f_v, u_v = _frame_from_dir(arm_dir, Vector((0, -1, 0)))
        out_hint = Vector((sign * 0.55, 0.0, 0.85)).normalized()
        if r_v.dot(out_hint) < 0:
            r_v = -r_v
        f_v = u_v.cross(r_v).normalized()
        if f_v.dot(Vector((0, -1, 0))) < 0:
            f_v = -f_v

        for tier in range(3):
            t0 = -0.10 + tier * 0.18
            t1 = t0 + 0.22
            rad = 0.082 + tier * 0.008
            go, gi = [], []
            angs = [math.radians(a) for a in (-74, -50, -25, 0, 25, 50, 74)]
            for tv, rf in [(t0, rad), (t1, rad + 0.011)]:
                c = ua + u_v * (tv * (la - ua).length)
                ro, ri = [], []
                for a in angs:
                    n = (r_v * math.cos(a) + f_v * math.sin(a)).normalized()
                    ro.append(c + n * rf)
                    ri.append(c + n * (rf - 0.014))
                go.append(ro)
                gi.append(ri)
            mat = 'Ronin_ArmorCrimson' if tier == 0 else ('Ronin_MetalTrim' if tier == 1 else 'Ronin_ArmorDark')
            w_sode = {b_ua: 0.88, b_sh: 0.12} if tier == 0 else {b_ua: 1.0}
            cb.add_curved_plate(go, gi, w_sode, mat, smooth=True, edge_mat='Ronin_MetalTrim')

        # 3. Elbow mechanical joint cap
        cb.add_cylinder_part(
            la - u_v * 0.025, la + u_v * 0.025, 0.048, 0.046,
            {b_ua: 0.5, b_la: 0.5}, 'Ronin_MetalTrim', segs=20, bevel=0.004
        )

        # 4. Forearm Undersuit + Sleek Kote Cyber-Gauntlet
        fa_dir = (ha - la).normalized()
        fa_len = (ha - la).length
        fa_stations = [
            (0.00, 0.044, 0.046, 0.0, 0.0, 0.08),
            (0.25, 0.050, 0.051, 0.0, 0.0, 0.10),
            (0.65, 0.041, 0.042, 0.0, 0.0, 0.12),
            (1.00, 0.034, 0.036, 0.0, 0.0, 0.12),
        ]
        def _la_w(t, b_ua=b_ua, b_la=b_la, b_ha=b_ha):
            if t < 0.15:
                k = t / 0.15
                return {b_ua: 0.35 * (1 - k), b_la: 0.65 + 0.35 * k}
            if t > 0.88:
                k = (t - 0.88) / 0.12
                return {b_la: 1.0 - 0.35 * k, b_ha: 0.35 * k}
            return {b_la: 1.0}
        cb.add_limb_loft(la, ha, fa_stations, _la_w, 'Ronin_Undersuit', segs=22, smooth=True)

        br_stations = [
            (0.18, 0.058, 0.055, 0.0, 0.0, 0.24),
            (0.48, 0.056, 0.053, 0.0, 0.0, 0.26),
            (0.86, 0.045, 0.043, 0.0, 0.0, 0.28),
            (0.96, 0.049, 0.046, 0.0, 0.0, 0.28),
        ]
        cb.add_limb_loft(la, ha, br_stations, lambda t, b=b_la: {b: 1.0}, 'Ronin_ArmorDark', segs=20, smooth=True)

        rf_v, ff_v, uf_v = _frame_from_dir(fa_dir, Vector((0, 0, 1)))
        if rf_v.dot(Vector((sign, 0, 0.5))) < 0:
            rf_v = -rf_v
        # Crisp thin cyan energy accent band on wrist
        cb.add_cylinder_part(
            la + uf_v * (fa_len * 0.79), la + uf_v * (fa_len * 0.84),
            0.048, 0.047, {b_la: 1.0}, 'Ronin_GlowCyan', segs=20, bevel=0.001
        )
        # Sleek crimson outer vambrace ridge
        cb.add_cylinder_part(
            la + uf_v * (fa_len * 0.26) + rf_v * 0.028,
            la + uf_v * (fa_len * 0.74) + rf_v * 0.020,
            0.028, 0.021, {b_la: 1.0}, 'Ronin_ArmorCrimson', segs=12, bevel=0.003, smooth=True
        )

        # 5. Articulated Armored Gauntlet Hand + Curled Fingers + Thumb
        h_dir = (fg - ha).normalized()
        cb.add_limb_loft(
            ha, fg,
            [(0.0, 0.036, 0.024, 0, 0, 0.30),
             (0.5, 0.044, 0.024, 0, 0, 0.34),
             (1.0, 0.042, 0.021, 0, 0, 0.32)],
            lambda t, b=b_ha: {b: 1.0}, 'Ronin_ArmorDark', segs=16, smooth=True
        )
        cb.add_limb_loft(
            fg, ht,
            [(0.0, 0.040, 0.019, 0, 0, 0.32),
             (0.55, 0.038, 0.016, 0, -0.008, 0.32),
             (1.0, 0.030, 0.012, 0, -0.014, 0.28)],
            lambda t, bh=b_ha, bf=b_fg: {bh: max(0.0, 0.35 - t), bf: min(1.0, 0.65 + t)},
            'Ronin_MetalTrim', segs=16, smooth=True
        )
        thumb_base = ha.lerp(fg, 0.45) + Vector((-sign * 0.014, -0.028, -0.008))
        thumb_tip = thumb_base + h_dir * 0.042 + Vector((-sign * 0.010, -0.022, -0.012))
        cb.add_cylinder_part(thumb_base, thumb_tip, 0.013, 0.010, {b_ha: 0.7, b_fg: 0.3},
                             'Ronin_MetalTrim', segs=12, bevel=0.002)


def _build_legs_and_boots(cb, j):
    """Builds smooth athletic hakama thighs, armored knee guards, cyber shin greaves & tabi boots."""
    for s, sign in [('L', 1.0), ('R', -1.0)]:
        ul, ll, ft, to = j[f'UpperLeg.{s}'], j[f'LowerLeg.{s}'], j[f'Foot.{s}'], j[f'Toes.{s}']
        b_ul, b_ll, b_ft, b_to = f'UpperLeg.{s}', f'LowerLeg.{s}', f'Foot.{s}', f'Toes.{s}'

        ul_stations = [
            (0.00, 0.090, 0.096, 0.0, 0.004, 0.14),
            (0.24, 0.096, 0.100, sign * 0.006, -0.006, 0.16),
            (0.58, 0.084, 0.088, sign * 0.004, -0.004, 0.16),
            (0.86, 0.066, 0.070, 0.0, 0.0, 0.14),
            (1.00, 0.060, 0.064, 0.0, 0.0, 0.12),
        ]
        def _ul_w(t, b_ul=b_ul, b_ll=b_ll):
            if t < 0.16:
                k = t / 0.16
                return {'Hips': 0.50 * (1 - k), b_ul: 0.50 + 0.50 * k}
            if t > 0.86:
                k = (t - 0.86) / 0.14
                return {b_ul: 1.0 - 0.35 * k, b_ll: 0.35 * k}
            return {b_ul: 1.0}
        cb.add_limb_loft(ul, ll, ul_stations, _ul_w, 'Ronin_ClothDark', segs=24, smooth=True)

        th_mid = ul.lerp(ll, 0.45)
        cb.add_beveled_box(
            center=(th_mid.x + sign * 0.074, th_mid.y - 0.008, th_mid.z),
            size=(0.024, 0.105, 0.165),
            rot_euler=(0, sign * math.radians(-5), 0),
            weights={b_ul: 1.0},
            mat_name='Ronin_ArmorDark',
            bevel=0.006,
            taper_top=(0.9, 1.08),
            taper_bot=(0.85, 0.86),
        )
        cb.add_limb_loft(
            ul.lerp(ll, 0.34), ul.lerp(ll, 0.41),
            [(0.0, 0.094, 0.097, 0, 0, 0.16), (1.0, 0.091, 0.094, 0, 0, 0.16)],
            lambda t, b=b_ul: {b: 1.0}, 'Ronin_ClothCrimson', segs=24, cap_start=False, cap_end=False
        )

        # Sculpted Armored Knee Guard (Tateage)
        cb.add_beveled_box(
            center=(ll.x, ll.y - 0.070, ll.z + 0.012),
            size=(0.088, 0.042, 0.112),
            rot_euler=(math.radians(-6), 0, 0),
            weights={b_ll: 0.78, b_ul: 0.22},
            mat_name='Ronin_ArmorCrimson',
            bevel=0.009,
            taper_top=(1.12, 0.8),
            taper_bot=(0.82, 0.9),
        )
        cb.add_beveled_box(
            center=(ll.x, ll.y - 0.088, ll.z + 0.018),
            size=(0.046, 0.016, 0.056),
            rot_euler=(math.radians(-6), 0, 0),
            weights={b_ll: 0.78, b_ul: 0.22},
            mat_name='Ronin_MetalTrim',
            bevel=0.003,
        )

        # Lower Leg Undersuit + Suneate Cyber-Shin Greaves
        ll_stations = [
            (0.00, 0.060, 0.064, 0.0, 0.0, 0.12),
            (0.28, 0.068, 0.074, 0.0, 0.008, 0.14),
            (0.68, 0.054, 0.058, 0.0, 0.002, 0.14),
            (1.00, 0.045, 0.049, 0.0, 0.0, 0.12),
        ]
        def _ll_w(t, b_ul=b_ul, b_ll=b_ll, b_ft=b_ft):
            if t < 0.14:
                k = t / 0.14
                return {b_ul: 0.35 * (1 - k), b_ll: 0.65 + 0.35 * k}
            if t > 0.88:
                k = (t - 0.88) / 0.12
                return {b_ll: 1.0 - 0.40 * k, b_ft: 0.40 * k}
            return {b_ll: 1.0}
        cb.add_limb_loft(ll, ft, ll_stations, _ll_w, 'Ronin_Undersuit', segs=22, smooth=True)

        greave_stations = [
            (0.14, 0.074, 0.078, 0.0, -0.010, 0.26),
            (0.42, 0.072, 0.076, 0.0, -0.008, 0.28),
            (0.84, 0.060, 0.064, 0.0, -0.006, 0.28),
            (0.95, 0.065, 0.068, 0.0, -0.006, 0.28),
        ]
        cb.add_limb_loft(ll, ft, greave_stations, lambda t, b=b_ll: {b: 1.0}, 'Ronin_ArmorDark', segs=20, smooth=True)

        sh_mid = ll.lerp(ft, 0.52)
        cb.add_beveled_box(
            center=(sh_mid.x, sh_mid.y - 0.066, sh_mid.z),
            size=(0.036, 0.024, 0.245),
            rot_euler=(math.radians(-4), 0, 0),
            weights={b_ll: 1.0},
            mat_name='Ronin_MetalTrim',
            bevel=0.004,
            taper_top=(1.15, 0.9),
            taper_bot=(0.75, 0.85),
        )
        cb.add_beveled_box(
            center=(sh_mid.x + sign * 0.066, sh_mid.y - 0.012, sh_mid.z + 0.02),
            size=(0.009, 0.014, 0.110),
            rot_euler=(0, 0, 0),
            weights={b_ll: 1.0},
            mat_name='Ronin_GlowCyan',
            bevel=0.002,
        )

        # Futuristic Armored Tabi Boots
        cb.add_beveled_box(
            center=(ft.x, ft.y - 0.042, 0.050),
            size=(0.098, 0.165, 0.096),
            rot_euler=(0, 0, 0),
            weights={b_ft: 1.0},
            mat_name='Ronin_ArmorDark',
            bevel=0.009,
            taper_top=(0.88, 0.85),
            taper_bot=(1.04, 1.04),
        )
        cb.add_beveled_box(
            center=(ft.x, ft.y - 0.072, 0.078),
            size=(0.080, 0.105, 0.042),
            rot_euler=(math.radians(24), 0, 0),
            weights={b_ft: 0.85, b_to: 0.15},
            mat_name='Ronin_ArmorCrimson',
            bevel=0.007,
        )
        cb.add_beveled_box(
            center=(to.x, to.y - 0.032, 0.032),
            size=(0.096, 0.105, 0.064),
            rot_euler=(0, 0, 0),
            weights={b_to: 0.85, b_ft: 0.15},
            mat_name='Ronin_ArmorDark',
            bevel=0.008,
            taper_top=(0.86, 0.78),
            taper_bot=(1.02, 1.04),
        )
        cb.add_beveled_box(
            center=(ft.x, ft.y - 0.075, 0.010),
            size=(0.104, 0.255, 0.020),
            rot_euler=(0, 0, 0),
            weights={b_ft: 0.65, b_to: 0.35},
            mat_name='Ronin_Undersuit',
            bevel=0.003,
        )


def _build_scarf(cb, j):
    """Builds a sleek, wind-sculpted multi-pleated crimson samurai scarf with pointed swallowtail."""
    pts = [j['Scarf_0'], j['Scarf_1'], j['Scarf_2'], j['Scarf_3'], j['Scarf_4'], j['Scarf_End']]
    bone_names = ['Scarf_0', 'Scarf_1', 'Scarf_2', 'Scarf_3', 'Scarf_4']

    nu = 28
    nv = 9  # smooth cloth pleats across width!
    go, gi, wg = [], [], []

    def eval_chain(u):
        f = u * (len(pts) - 1)
        idx = min(len(pts) - 2, int(f))
        t = f - idx
        p = pts[idx].lerp(pts[idx + 1], t)
        if idx == 0 and t < 0.2:
            w = {'Chest': 0.45 * (1.0 - t / 0.2), 'Scarf_0': 0.55 + 0.45 * (t / 0.2)}
        elif idx < len(bone_names) - 1:
            w = {bone_names[idx]: 1.0 - t, bone_names[idx + 1]: t}
        else:
            w = {bone_names[-1]: 1.0}
        return p, w

    for iu in range(nu):
        u = iu / (nu - 1)
        p, w = eval_chain(u)
        p_next, _ = eval_chain(min(1.0, u + 0.025))
        tang = (p_next - p).normalized()
        side = Vector((1.0, 0.0, 0.0))
        norm = tang.cross(side).normalized()
        side = norm.cross(tang).normalized()

        # Sleek narrow-at-knot, graceful flowing mid-ribbon, sharp dynamic swallowtail tip
        width = 0.056 + 0.044 * math.sin(u * math.pi * 0.82)
        if u > 0.78:
            width *= max(0.28, 1.0 - ((u - 0.78) / 0.22) * 0.65)
        thick = 0.008 * (1.0 - 0.45 * u)
        wave_z = 0.022 * math.sin(u * math.pi * 2.8) * u

        ro, ri, rw = [], [], []
        for iv in range(nv):
            v = (iv / (nv - 1)) * 2.0 - 1.0  # -1..+1
            # Soft vertical cloth folds + gentle U-cupping
            pleat = 0.007 * math.cos(v * math.pi * 2.0) * (0.3 + 0.7 * u) + 0.012 * (v * v) * u
            # Sharp stylish swallowtail notch at the very end
            notch = -0.085 * (1.0 - abs(v)) * max(0.0, (u - 0.84) / 0.16)
            base = p + side * (v * width) + norm * (wave_z + pleat) + tang * notch
            ro.append(base + norm * (thick * 0.5))
            ri.append(base - norm * (thick * 0.5))
            rw.append(w)
        go.append(ro)
        gi.append(ri)
        wg.append(rw)

    cb.add_curved_plate(go, gi, wg, 'Ronin_ClothCrimson', smooth=True)
    # Subtle metallic gold stripe near tail end
    cb.add_curved_plate(go[20:23], gi[20:23], wg[20:23], 'Ronin_GoldAccent', smooth=True)


def _build_scabbard(cb, j):
    """Builds curved dark-lacquer Saya scabbard mounted on Ronin's left hip."""
    p0 = j['Scabbard']
    p1 = j['ScabbardEnd']
    axis = (p1 - p0).normalized()
    length = (p1 - p0).length + 0.44
    r_v, f_v, u_v = _frame_from_dir(axis, Vector((0, 0, 1)))

    rings = []
    for k in range(12):
        t = k / 11.0
        dist = -0.10 + t * length
        sori = 0.028 * (t * t)
        center = p0 + u_v * dist + f_v * sori
        rx = 0.018 * (1.0 - 0.16 * t)
        ry = 0.032 * (1.0 - 0.14 * t)
        pts = _ellipse_ring(rx, ry, segs=16, squircle=0.28)
        rings.append([center + r_v * px + f_v * py for (px, py) in pts])
    cb.add_loft(rings, [{'Scabbard': 1.0}] * len(rings), 'Ronin_ArmorDark', cap_start=True, cap_end=True, smooth=True)

    cb.add_cylinder_part(p0 - u_v * 0.105, p0 - u_v * 0.070, 0.025, 0.025,
                         {'Scabbard': 1.0}, 'Ronin_GoldAccent', segs=16, bevel=0.002)
    cb.add_cylinder_part(p0 + u_v * 0.04, p0 + u_v * 0.14, 0.028, 0.028,
                         {'Scabbard': 1.0}, 'Ronin_ClothCrimson', segs=16, bevel=0.003)


def build_katana_object(j, materials, armature_obj, collection):
    """
    Builds Ronin's bold, unmistakable curved Plasma Cyber-Katana bound to Weapon_R.
    Wider silhouette & glowing electric cyan plasma cutting edge so it pops in 2.5D combat!
    """
    cb = CharacterBuilder('Ronin_Katana', materials)
    w = {'Weapon_R': 1.0}

    p0 = j['Weapon_R']
    p_tip = j['Weapon_R_Tip']
    u_v = (p_tip - p0).normalized()
    edge_hint = Vector((0.0, -0.3, -1.0)).normalized()
    r_v = u_v.cross(edge_hint).normalized()
    e_v = r_v.cross(u_v).normalized()

    # 1. Tsuka (handle centered cleanly in right palm)
    tsuka_rings = []
    for k in range(11):
        t = k / 10.0
        dist = -0.17 + t * 0.27
        rib = 0.0020 * math.sin(t * math.pi * 10.0)
        c = p0 + u_v * dist
        pts = _ellipse_ring(0.014 + rib, 0.021 + rib, segs=16, squircle=0.30)
        tsuka_rings.append([c + r_v * px + e_v * py for (px, py) in pts])
    cb.add_loft(tsuka_rings, [w] * len(tsuka_rings), 'Ronin_ClothCrimson', cap_start=True, cap_end=True, smooth=True)

    cb.add_cylinder_part(p0 - u_v * 0.190, p0 - u_v * 0.168, 0.018, 0.019, w, 'Ronin_GoldAccent', segs=14)

    # 2. Octagonal Gold + Carbon Tsuba Handguard
    cb.add_cylinder_part(p0 + u_v * 0.098, p0 + u_v * 0.114, 0.048, 0.048, w, 'Ronin_GoldAccent',
                         segs=8, bevel=0.003, smooth=False)
    cb.add_cylinder_part(p0 + u_v * 0.100, p0 + u_v * 0.112, 0.035, 0.035, w, 'Ronin_ArmorDark',
                         segs=8, bevel=0.002, smooth=False)

    # 3. Habaki Collar
    cb.add_cylinder_part(p0 + u_v * 0.114, p0 + u_v * 0.152, 0.023, 0.020, w, 'Ronin_MetalTrim', segs=10)

    # 4. Bold Curved Steel Spine + Vibrant Glowing Electric Cyan Plasma Edge!
    blade_len = 0.96
    n_seg = 20
    spine_rings = []
    plasma_rings = []

    for k in range(n_seg):
        t = k / (n_seg - 1)
        dist = 0.150 + t * blade_len
        sori = -0.048 * (t * t)
        tip_taper = 1.0 if t < 0.87 else max(0.05, 1.0 - ((t - 0.87) / 0.13) ** 1.35)
        half_thick = 0.0058 * (1.0 - 0.30 * t) * max(0.25, tip_taper)
        spine_w = 0.022 * (1.0 - 0.20 * t) * tip_taper
        edge_w = 0.020 * (1.0 - 0.16 * t) * tip_taper

        c = p0 + u_v * dist + e_v * sori
        s_ring = [
            c - e_v * spine_w - r_v * (half_thick * 0.78),
            c - e_v * spine_w + r_v * (half_thick * 0.78),
            c + e_v * 0.002 + r_v * half_thick,
            c + e_v * 0.002 - r_v * half_thick,
        ]
        spine_rings.append(s_ring)

        p_ring = [
            c + e_v * 0.001 - r_v * (half_thick * 0.88),
            c + e_v * 0.001 + r_v * (half_thick * 0.88),
            c + e_v * (edge_w * 0.65) + r_v * (half_thick * 0.38),
            c + e_v * edge_w,
            c + e_v * (edge_w * 0.65) - r_v * (half_thick * 0.38),
        ]
        plasma_rings.append(p_ring)

    cb.add_loft(spine_rings, [w] * n_seg, 'Ronin_BladeSteel', cap_start=True, cap_end=True, smooth=False)
    cb.add_loft(plasma_rings, [w] * n_seg, 'Ronin_PlasmaEdge', cap_start=True, cap_end=True, smooth=False)

    return cb.build_object(armature_obj, collection)


def build_ronin(materials, collection=None):
    if collection is None:
        collection = bpy.context.scene.collection

    joints = get_skeleton_joints()
    arm_obj = build_armature(joints, collection)

    cb = CharacterBuilder('Ronin_Body', materials)
    _build_torso_and_armor(cb, joints)
    _build_head_and_kabuto(cb, joints)
    _build_arms_and_pauldrons(cb, joints)
    _build_legs_and_boots(cb, joints)
    _build_scarf(cb, joints)
    _build_scabbard(cb, joints)

    body_obj = cb.build_object(arm_obj, collection)
    katana_obj = build_katana_object(joints, materials, arm_obj, collection)

    return arm_obj, body_obj, katana_obj, joints
