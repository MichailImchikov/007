r"""
build_vfx.py - High-craft 3D combat VFX meshes authored in Blender 5.3.1 for Unity Smash mode:
  1. ChainLink        - Heavy beveled iron chain link with glowing spectral inner rune core (interlocks 0/90 deg!)
  2. ReaperHook       - Wicked 3-pronged barbed spectral scythe-hook with collar & blazing emerald blades
  3. GrappleClaw      - Tactical cyber grapple claw + lime laser emitter (Vector)
  4. BoomerangScythe  - Spinning spectral scythe projectile (Phantom)
  5. ThrowingAxe      - Spinning brutal plasma war-axe projectile (Berserk)
  6. EnergyCrescent   - Razor-curved plasma wave slash (Ronin)
  7. LightSpear       - Ornate winged plasma javelin (Valkyrie)
  8. IceLance         - Jagged crystalline glacial icicle spear (Frost)
  9. FlameGrenade     - Ribbed bouncing incendiary grenade (Pyro)
  10. FireMeteor      - Jagged volcanic asteroid with molten glowing cracks (Pyro Ult)
  11. ChronoGear      - Ornate golden clockwork stasis gear-orb (Chronos)
  12. IcePrison       - Jagged faceted crystal glacier prison encasing frozen targets (Frost)
  13. TrapMine        - Sci-fi proximity mine / arcane rune pedestal (Pyro / Arcanus / Vector)
  14. HeavenSpear     - Colossal sky-descending celestial spear monument (Valkyrie)

Run:
  "F:\Steam\steamapps\common\Blender\blender.exe" --background --factory-startup --python "f:\007\Tools\Blender\vfx\build_vfx.py"
"""
import math
import os
import random
import sys
import time
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
COMMON = os.path.normpath(os.path.join(HERE, '..', 'fighters', 'common'))
if COMMON not in sys.path:
    sys.path.insert(0, COMMON)

from fighter_core import (
    CharacterBuilder,
    clear_scene,
    create_materials,
    ellipse_ring,
    write_materials_manifest,
)

UNITY_VFX_DIR = r"F:\007\Assets\_Game\Resources\Smash\VFX"


def _build_static_object(cb, collection):
    """Builds a clean static Mesh Object (no armature needed) with normals & materials."""
    bmesh.ops.recalc_face_normals(cb.bm, faces=cb.bm.faces)
    mesh = bpy.data.meshes.new(cb.name + '_Mesh')
    cb.bm.to_mesh(mesh)
    cb.bm.free()
    for mname in cb.mat_names:
        mesh.materials.append(cb.materials[mname])
    obj = bpy.data.objects.new(cb.name, mesh)
    collection.objects.link(obj)
    return obj


def _export_vfx(name, obj, manifest, face_2d_camera=False):
    if face_2d_camera:
        # Proper +1-det rotation: Blender (lx, ly, lz) -> (-lx, +lz, +ly) so after FBX axis_forward='-Z', axis_up='Y'
        # the mesh arrives in Unity facing the 2.5D camera with exact (+X right/forward, +Y up) and outward normals!
        m = Matrix((
            (-1.0,  0.0,  0.0, 0.0),
            ( 0.0,  0.0,  1.0, 0.0),
            ( 0.0,  1.0,  0.0, 0.0),
            ( 0.0,  0.0,  0.0, 1.0),
        ))
        obj.data.transform(m)
        obj.data.update()

    os.makedirs(UNITY_VFX_DIR, exist_ok=True)
    fbx_path = os.path.join(UNITY_VFX_DIR, f'{name}.fbx')
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        object_types={'MESH'},
        use_mesh_modifiers=False,
        mesh_smooth_type='FACE',
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True,
        axis_forward='-Z',
        axis_up='Y',
        bake_anim=False,
        path_mode='AUTO',
    )
    print(f"[VFX] Exported {name}.fbx | Verts={len(obj.data.vertices)}, Polys={len(obj.data.polygons)}")


def _make_stadium_link(cb, length_x, width_y, tube_r, mat_outer, mat_inner=None):
    """
    Creates a real 3D elongated iron chain link oriented along +X (length_x), lying in XY plane.
    At origin (0,0,0), extends from -length_x/2 to +length_x/2 along X so alternating links
    rotated 90° around X interlock physically with zero gaps!
    """
    half_straight = max(0.01, (length_x - width_y) * 0.5)
    arc_r = width_y * 0.5
    n_arc = 10
    centerline = []
    # Right semicircle (+X)
    for i in range(n_arc + 1):
        a = -math.pi * 0.5 + math.pi * (i / n_arc)
        centerline.append(Vector((half_straight + arc_r * math.cos(a), arc_r * math.sin(a), 0.0)))
    # Left semicircle (-X)
    for i in range(n_arc + 1):
        a = math.pi * 0.5 + math.pi * (i / n_arc)
        centerline.append(Vector((-half_straight + arc_r * math.cos(a), arc_r * math.sin(a), 0.0)))

    n_pts = len(centerline)
    # Remove duplicate seam points
    clean = []
    for p in centerline:
        if not clean or (p - clean[-1]).length > 1e-4:
            clean.append(p)
    if (clean[0] - clean[-1]).length < 1e-4:
        clean.pop()
    n_pts = len(clean)

    # Outer sculpted octagonal beveled iron ring
    segs = 8
    rings = []
    for i in range(n_pts):
        p_prev = clean[(i - 1) % n_pts]
        p_cur = clean[i]
        p_next = clean[(i + 1) % n_pts]
        tang = (p_next - p_prev).normalized()
        up = Vector((0.0, 0.0, 1.0))
        rad_out = tang.cross(up).normalized()
        ring = []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            # Slightly flattened/forged iron cross-section!
            ox = math.cos(ang) * tube_r * 1.15
            oz = math.sin(ang) * tube_r * 0.92
            ring.append(p_cur + rad_out * ox + up * oz)
        rings.append(ring)

    v_rings = [[cb._add_vert(p, {}) for p in r] for r in rings]
    for i in range(n_pts):
        r0 = v_rings[i]
        r1 = v_rings[(i + 1) % n_pts]
        for s in range(segs):
            s2 = (s + 1) % segs
            # Alternate forged facets with glowing inner seam!
            mat = mat_inner if (mat_inner and s in (3, 4)) else mat_outer
            cb._add_face([r0[s], r0[s2], r1[s2], r1[s]], mat, smooth=False)


def main():
    t0 = time.time()
    clear_scene()
    coll = bpy.data.collections.new('SmashVFX')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('VFX', {
        'DarkIron':     dict(color=(0.14, 0.16, 0.20), metallic=0.92, roughness=0.28, coat=0.30, bump=(200, 0.05, 0.05)),
        'BrushedSteel': dict(color=(0.56, 0.62, 0.70), metallic=0.96, roughness=0.18, coat=0.25),
        'GoldMetal':    dict(color=(0.95, 0.74, 0.20), metallic=0.96, roughness=0.18, coat=0.35),
        'ObsidianRock': dict(color=(0.12, 0.08, 0.08), metallic=0.25, roughness=0.68, bump=(120, 0.12, 0.08)),
        'GlowEmerald':  dict(color=(0.16, 1.00, 0.64), metallic=0.0, roughness=0.08, emission=(0.16, 1.00, 0.64), emission_strength=6.5, unity_emission_mult=4.4),
        'GlowCyan':     dict(color=(0.18, 0.92, 1.00), metallic=0.0, roughness=0.08, emission=(0.18, 0.92, 1.00), emission_strength=6.5, unity_emission_mult=4.4),
        'GlowLime':     dict(color=(0.24, 1.00, 0.46), metallic=0.0, roughness=0.08, emission=(0.24, 1.00, 0.46), emission_strength=6.2, unity_emission_mult=4.2),
        'GlowFire':     dict(color=(1.00, 0.36, 0.06), metallic=0.0, roughness=0.08, emission=(1.00, 0.36, 0.06), emission_strength=7.0, unity_emission_mult=4.6),
        'GlowGold':     dict(color=(1.00, 0.80, 0.18), metallic=0.0, roughness=0.08, emission=(1.00, 0.80, 0.18), emission_strength=6.0, unity_emission_mult=4.0),
        'GlowCrimson':  dict(color=(1.00, 0.16, 0.18), metallic=0.0, roughness=0.08, emission=(1.00, 0.16, 0.18), emission_strength=6.8, unity_emission_mult=4.5),
        'IceCrystal':   dict(color=(0.42, 0.88, 1.00), metallic=0.20, roughness=0.10, coat=0.90, emission=(0.24, 0.72, 1.00), emission_strength=2.2, unity_emission_mult=1.8),
        'GlowIce':      dict(color=(0.58, 0.96, 1.00), metallic=0.0, roughness=0.06, emission=(0.58, 0.96, 1.00), emission_strength=5.8, unity_emission_mult=3.8),
    })

    all_objs = []

    # 1. ChainLink (real 3D forged iron chain link along +X, length=0.42m, width=0.20m)
    cb = CharacterBuilder('ChainLink', mats)
    _make_stadium_link(cb, length_x=0.42, width_y=0.20, tube_r=0.036, mat_outer='DarkIron', mat_inner='GlowEmerald')
    # Central iron stud bar across link (classic heavy anchor/reaper chain look!)
    cb.add_beveled_box((0.0, 0.0, 0.0), (0.055, 0.14, 0.055), (0, 0, 0), {}, 'BrushedSteel', bevel=0.006)
    o = _build_static_object(cb, coll)
    _export_vfx('ChainLink', o, manifest)
    all_objs.append(o)

    # 2. ReaperHook (wicked barbed spectral hook pointing along +X!)
    cb = CharacterBuilder('ReaperHook', mats)
    # Chain shackle loop at X=-0.10
    _make_stadium_link(cb, length_x=0.22, width_y=0.14, tube_r=0.026, mat_outer='DarkIron', mat_inner='GlowEmerald')
    # Armored skull-collar hub at X=0.08..0.24
    cb.add_cylinder_part((0.04, 0, 0), (0.24, 0, 0), 0.075, 0.095, {}, 'DarkIron', segs=10, bevel=0.008)
    cb.add_cylinder_part((0.12, 0, 0), (0.18, 0, 0), 0.102, 0.102, {}, 'GlowEmerald', segs=10, bevel=0.003)
    # Main wicked forward spear-fang (+X)
    cb.add_cylinder_part((0.22, 0, 0), (0.68, 0, 0), 0.065, 0.006, {}, 'BrushedSteel', segs=6, bevel=0.0)
    cb.add_cylinder_part((0.28, 0, 0), (0.72, 0, 0), 0.036, 0.004, {}, 'GlowEmerald', segs=4, bevel=0.0)
    # Twin giant sweeping backward-barbed reaper claws (+Y and -Y in XY combat plane!)
    for sign in (-1, 1):
        c_rings = []
        e_rings = []
        for k in range(10):
            t = k / 9.0
            # Curves forward, flares wide outward, then hooks sharply backward like a brutal anchor-scythe!
            px = 0.22 + 0.30 * math.sin(t * math.pi * 0.72) - 0.34 * (t ** 1.8)
            py = sign * (0.05 + 0.34 * (t ** 0.82))
            taper = 1.0 - 0.88 * (t ** 1.3)
            w_rad = 0.052 * taper
            th = 0.020 * max(0.25, taper)
            c = Vector((px, py, 0.0))
            c_rings.append([
                c + Vector((w_rad, 0, -th)), c + Vector((w_rad, 0, th)),
                c + Vector((-w_rad * 0.4, 0, th)), c + Vector((-w_rad * 0.4, 0, -th)),
            ])
            e_rings.append([
                c + Vector((-w_rad * 0.35, 0, -th * 0.7)),
                c + Vector((-w_rad * 0.35, 0, th * 0.7)),
                c + Vector((-w_rad * 1.45, -sign * 0.02, 0.0)),
            ])
        cb.add_loft(c_rings, [{}] * 10, 'DarkIron', cap_start=True, cap_end=True, smooth=False)
        cb.add_loft(e_rings, [{}] * 10, 'GlowEmerald', cap_start=True, cap_end=True, smooth=False)
    o = _build_static_object(cb, coll)
    _export_vfx('ReaperHook', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 3. GrappleClaw (Vector's sleek 3-prong cyber grapple anchor pointing along +X)
    cb = CharacterBuilder('GrappleClaw', mats)
    cb.add_cylinder_part((-0.06, 0, 0), (0.22, 0, 0), 0.055, 0.072, {}, 'DarkIron', segs=12, bevel=0.005)
    cb.add_cylinder_part((0.06, 0, 0), (0.14, 0, 0), 0.078, 0.078, {}, 'GlowLime', segs=12, bevel=0.002)
    cb.add_cylinder_part((0.20, 0, 0), (0.48, 0, 0), 0.042, 0.006, {}, 'GlowLime', segs=6)
    for k in range(3):
        a = k * (2.0 * math.pi / 3.0)
        dy, dz = math.cos(a), math.sin(a)
        p_a = Vector((0.18, dy * 0.05, dz * 0.05))
        p_b = Vector((0.28, dy * 0.22, dz * 0.22))
        p_c = Vector((0.06, dy * 0.26, dz * 0.26))
        cb.add_cylinder_part(p_a, p_b, 0.028, 0.022, {}, 'BrushedSteel', segs=6)
        cb.add_cylinder_part(p_b, p_c, 0.022, 0.005, {}, 'GlowLime', segs=6)
    o = _build_static_object(cb, coll)
    _export_vfx('GrappleClaw', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 4. BoomerangScythe (Spinning spectral twin-crescent reaper wheel in XY plane!)
    cb = CharacterBuilder('BoomerangScythe', mats)
    cb.add_cylinder_part((0, 0, -0.04), (0, 0, 0.04), 0.14, 0.14, {}, 'DarkIron', segs=14, bevel=0.006)
    cb.add_torus_ring((0, 0, 0), 0.16, 0.024, (0, 0, 0), {}, 'GlowEmerald', major_segs=20, minor_segs=8)
    for rot_off in (0.0, math.pi):
        sp_r, ed_r = [], []
        for k in range(12):
            t = k / 11.0
            a = rot_off + t * math.pi * 0.82
            rad = 0.18 + 0.56 * (t ** 0.75)
            taper = 1.0 - 0.85 * (t ** 1.6)
            bw = 0.075 * taper
            th = 0.018 * max(0.3, taper)
            ca, sa = math.cos(a), math.sin(a)
            c = Vector((ca * rad, sa * rad, 0.0))
            n_out = Vector((ca, sa, 0.0))
            sp_r.append([c - n_out * bw - Vector((0, 0, th)), c - n_out * bw + Vector((0, 0, th)),
                         c + Vector((0, 0, th)), c - Vector((0, 0, th))])
            ed_r.append([c - Vector((0, 0, th * 0.7)), c + Vector((0, 0, th * 0.7)), c + n_out * (bw * 1.35)])
        cb.add_loft(sp_r, [{}] * 12, 'DarkIron', cap_start=True, cap_end=True, smooth=False)
        cb.add_loft(ed_r, [{}] * 12, 'GlowEmerald', cap_start=True, cap_end=True, smooth=False)
    o = _build_static_object(cb, coll)
    _export_vfx('BoomerangScythe', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 5. ThrowingAxe (Spinning brutal molten twin-headed war-axe in XY plane!)
    cb = CharacterBuilder('ThrowingAxe', mats)
    cb.add_cylinder_part((0, -0.45, 0), (0, 0.45, 0), 0.032, 0.036, {}, 'DarkIron', segs=12, bevel=0.004)
    for sign in (-1, 1):
        rings = []
        for dx, hy, th in [(0.04, 0.12, 0.032), (0.20, 0.24, 0.022), (0.36, 0.34, 0.014), (0.48, 0.38, 0.005)]:
            c = Vector((sign * dx, 0.14, 0.0))
            rings.append([c + Vector((0, hy, 0)), c + Vector((0, 0, th)), c + Vector((0, -hy, 0)), c + Vector((0, 0, -th))])
        cb.add_loft(rings[:3], [{}] * 3, 'DarkIron', cap_start=True, cap_end=False, smooth=False)
        cb.add_loft(rings[2:], [{}] * 2, 'GlowCrimson', cap_start=False, cap_end=True, smooth=False)
    o = _build_static_object(cb, coll)
    _export_vfx('ThrowingAxe', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 6. EnergyCrescent (Ronin's blazing curved plasma wave slash moving along +X)
    cb = CharacterBuilder('EnergyCrescent', mats)
    rings = []
    n_c = 15
    for k in range(n_c):
        t = (k / (n_c - 1)) * 2.0 - 1.0  # -1..+1
        a = t * math.radians(78)
        cx = math.cos(a) * 0.72 - 0.25
        cy = math.sin(a) * 0.88
        width = (1.0 - t * t) * 0.28 + 0.02
        th = (1.0 - t * t) * 0.055 + 0.008
        n_f = Vector((math.cos(a), math.sin(a), 0.0))
        c = Vector((cx, cy, 0.0))
        rings.append([
            c + n_f * (width * 0.9),
            c + Vector((0, 0, th)),
            c - n_f * (width * 0.8),
            c - Vector((0, 0, th)),
        ])
    cb.add_loft(rings, [{}] * n_c, 'GlowCyan', cap_start=True, cap_end=True, smooth=True)
    o = _build_static_object(cb, coll)
    _export_vfx('EnergyCrescent', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 7. LightSpear (Valkyrie's winged golden-cyan javelin pointing along +X)
    cb = CharacterBuilder('LightSpear', mats)
    cb.add_cylinder_part((-0.72, 0, 0), (0.36, 0, 0), 0.024, 0.028, {}, 'GoldMetal', segs=12, bevel=0.003)
    for sign in (-1, 1):
        cb.add_cylinder_part((0.28, 0, 0), (0.14, sign * 0.18, 0), 0.032, 0.008, {}, 'GoldMetal', segs=8)
    sp = []
    for x, ry, rz in [(0.32, 0.045, 0.024), (0.50, 0.088, 0.036), (0.98, 0.005, 0.005)]:
        sp.append([Vector((x, ry, 0)), Vector((x, 0, rz)), Vector((x, -ry, 0)), Vector((x, 0, -rz))])
    cb.add_loft(sp, [{}] * len(sp), 'GlowCyan', cap_start=True, cap_end=True, smooth=False)
    o = _build_static_object(cb, coll)
    _export_vfx('LightSpear', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 8. IceLance (Frost's jagged faceted icicle spear pointing along +X)
    cb = CharacterBuilder('IceLance', mats)
    sp = []
    for x, r in [(-0.58, 0.008), (-0.18, 0.095), (0.16, 0.115), (0.45, 0.068), (0.88, 0.005)]:
        pts = ellipse_ring(r, r, segs=6)
        sp.append([Vector((x, px, py)) for (px, py) in pts])
    cb.add_loft(sp, [{}] * len(sp), 'GlowIce', cap_start=True, cap_end=True, smooth=False)
    for sign in (-1, 1):
        cb.add_cylinder_part((-0.05, 0, 0), (-0.32, sign * 0.20, 0), 0.045, 0.005, {}, 'IceCrystal', segs=5)
    o = _build_static_object(cb, coll)
    _export_vfx('IceLance', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 9. FlameGrenade (Pyro's chunky ribbed incendiary grenade!)
    cb = CharacterBuilder('FlameGrenade', mats)
    cb.add_sphere_part((0, 0, 0), (0.28, 0.34, 0.28), (0, 0, 0), {}, 'DarkIron', segs=14, rings=10, smooth=False)
    cb.add_torus_ring((0, 0, 0), 0.29, 0.035, (math.radians(90), 0, 0), {}, 'GlowFire', major_segs=18, minor_segs=8)
    cb.add_torus_ring((0, 0, 0), 0.29, 0.035, (0, math.radians(90), 0), {}, 'GlowFire', major_segs=18, minor_segs=8)
    cb.add_cylinder_part((0, 0.28, 0), (0, 0.42, 0), 0.09, 0.11, {}, 'BrushedSteel', segs=10, bevel=0.005)
    o = _build_static_object(cb, coll)
    _export_vfx('FlameGrenade', o, manifest)
    all_objs.append(o)

    # 10. FireMeteor (Pyro Ult jagged volcanic asteroid with glowing magma core!)
    cb = CharacterBuilder('FireMeteor', mats)
    rng = random.Random(42)
    tmp = bmesh.new()
    bmesh.ops.create_icosphere(tmp, subdivisions=2, radius=0.58)
    for v in tmp.verts:
        n = 0.78 + 0.44 * rng.random()
        v.co *= n
    cb._merge_bmesh(tmp, {}, 'ObsidianRock', smooth=False)
    tmp.free()
    # Glowing molten magma core & protruding lava veins
    cb.add_sphere_part((0, 0, 0), 0.50, (0, 0, 0), {}, 'GlowFire', segs=12, rings=8, smooth=False)
    for i in range(6):
        a = i * math.pi / 3.0
        cb.add_crystal_part((math.cos(a) * 0.42, math.sin(a) * 0.42, (i % 2 - 0.5) * 0.25),
                            (0.14, 0.14, 0.34), (a, a * 0.7, 0), {}, 'GlowFire', segs=5)
    o = _build_static_object(cb, coll)
    _export_vfx('FireMeteor', o, manifest)
    all_objs.append(o)

    # 11. ChronoGear (Chronos's ornate golden clockwork stasis gear-orb!)
    cb = CharacterBuilder('ChronoGear', mats)
    cb.add_sphere_part((0, 0, 0), 0.22, (0, 0, 0), {}, 'GlowCyan', segs=16, rings=10)
    cb.add_torus_ring((0, 0, 0), 0.42, 0.042, (0, 0, 0), {}, 'GoldMetal', major_segs=28, minor_segs=8)
    cb.add_torus_ring((0, 0, 0), 0.31, 0.022, (0, 0, 0), {}, 'GlowCyan', major_segs=24, minor_segs=8)
    for k in range(12):
        a = k * (2.0 * math.pi / 12.0)
        cb.add_beveled_box((math.cos(a) * 0.48, math.sin(a) * 0.48, 0), (0.09, 0.065, 0.065),
                           (0, 0, a), {}, 'GoldMetal', bevel=0.008)
        if k % 3 == 0:
            cb.add_cylinder_part((0, 0, 0), (math.cos(a) * 0.40, math.sin(a) * 0.40, 0), 0.022, 0.018, {}, 'GoldMetal', segs=8)
    o = _build_static_object(cb, coll)
    _export_vfx('ChronoGear', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 12. IcePrison (Frost's jagged faceted glacier crystal prison around frozen fighters! Ground Z=0..2.15m)
    cb = CharacterBuilder('IcePrison', mats)
    # Central faceted ice monolith
    m_rings = []
    for z, r in [(0.0, 0.72), (0.45, 0.66), (1.25, 0.56), (1.85, 0.36), (2.22, 0.04)]:
        pts = ellipse_ring(r, r * 0.88, segs=7)
        m_rings.append([Vector((px, py, z)) for (px, py) in pts])
    cb.add_loft(m_rings, [{}] * len(m_rings), 'IceCrystal', cap_start=True, cap_end=True, smooth=False)
    # 7 outward-jutting jagged ice crystal spires around base!
    for k in range(7):
        a = k * (2.0 * math.pi / 7.0) + 0.25
        h_sp = 0.78 + (k % 3) * 0.28
        base = Vector((math.cos(a) * 0.45, math.sin(a) * 0.45, 0.0))
        tip = Vector((math.cos(a) * 0.88, math.sin(a) * 0.88, h_sp))
        cb.add_cylinder_part(base, tip, 0.16, 0.012, {}, 'GlowIce' if k % 2 == 0 else 'IceCrystal', segs=5, bevel=0.0)
    o = _build_static_object(cb, coll)
    _export_vfx('IcePrison', o, manifest)
    all_objs.append(o)

    # 13. TrapMine (Sci-fi glowing proximity mine / rune pedestal sitting cleanly at Z=0!)
    cb = CharacterBuilder('TrapMine', mats)
    cb.add_cylinder_part((0, 0, 0.0), (0, 0, 0.14), 0.42, 0.34, {}, 'DarkIron', segs=8, bevel=0.012)
    cb.add_cylinder_part((0, 0, 0.12), (0, 0, 0.22), 0.26, 0.18, {}, 'BrushedSteel', segs=8, bevel=0.008)
    cb.add_sphere_part((0, 0, 0.24), (0.16, 0.16, 0.11), (0, 0, 0), {}, 'GlowFire', segs=12, rings=8)
    for k in range(6):
        a = k * (math.pi / 3.0)
        cb.add_cylinder_part((math.cos(a) * 0.30, math.sin(a) * 0.30, 0.08),
                             (math.cos(a) * 0.46, math.sin(a) * 0.46, 0.22), 0.045, 0.012, {}, 'GlowGold', segs=6)
    o = _build_static_object(cb, coll)
    _export_vfx('TrapMine', o, manifest)
    all_objs.append(o)

    # 14. HeavenSpear (Colossal descending celestial spear monument, tip at Z=0 pointing DOWN!)
    cb = CharacterBuilder('HeavenSpear', mats)
    hs = []
    for z, rx, ry in [(0.0, 0.02, 0.02), (1.35, 0.52, 0.28), (1.85, 0.24, 0.16)]:
        hs.append([Vector((rx, 0, z)), Vector((0, ry, z)), Vector((-rx, 0, z)), Vector((0, -ry, z))])
    cb.add_loft(hs, [{}] * len(hs), 'GlowCyan', cap_start=True, cap_end=True, smooth=False)
    for sign in (-1, 1):
        cb.add_cylinder_part((0, 0, 1.90), (sign * 0.92, 0, 2.45), 0.16, 0.04, {}, 'GoldMetal', segs=8)
    cb.add_torus_ring((0, 0, 2.15), 0.55, 0.06, (math.radians(90), 0, 0), {}, 'GlowGold', major_segs=24, minor_segs=8)
    cb.add_cylinder_part((0, 0, 1.85), (0, 0, 7.20), 0.14, 0.10, {}, 'GoldMetal', segs=12, bevel=0.01)
    cb.add_cylinder_part((0, 0, 1.85), (0, 0, 7.20), 0.17, 0.12, {}, 'GlowCyan', segs=6)
    o = _build_static_object(cb, coll)
    _export_vfx('HeavenSpear', o, manifest)
    all_objs.append(o)

    # 15. EarthSpike (Titan's jagged erupting seismic rock + molten magma spikes from ground Z=0!)
    cb = CharacterBuilder('EarthSpike', mats)
    for k, (ox, oy, h, rad, tilt_x, mat_m) in enumerate([
        (0.0,  0.0,  1.65, 0.34,  0.0,  'ObsidianRock'),
        (-0.42, 0.06, 1.15, 0.24, -0.28, 'ObsidianRock'),
        (0.44, -0.05, 1.22, 0.25,  0.30, 'ObsidianRock'),
        (-0.22, -0.10, 0.95, 0.16, -0.15, 'GlowFire'),
        (0.24,  0.08, 0.98, 0.16,  0.18, 'GlowFire'),
    ]):
        base = Vector((ox, oy, -0.05))
        tip = Vector((ox + tilt_x, oy, h))
        cb.add_cylinder_part(base, tip, rad, 0.015, {}, mat_m, segs=5, bevel=0.0)
    o = _build_static_object(cb, coll)
    _export_vfx('EarthSpike', o, manifest)
    all_objs.append(o)

    # 16. LightningBolt (Spark's jagged 3D crackling electric bolt!)
    cb = CharacterBuilder('LightningBolt', mats)
    pts = [
        Vector((0.0, 0.0, 0.0)),
        Vector((0.28, 0.18, 0.04)),
        Vector((0.18, 0.42, -0.04)),
        Vector((0.52, 0.72, 0.05)),
        Vector((0.38, 1.02, -0.03)),
        Vector((0.76, 1.48, 0.0)),
    ]
    for i in range(len(pts) - 1):
        r0 = 0.095 * (1.0 - i * 0.14)
        r1 = 0.095 * (1.0 - (i + 1) * 0.14)
        cb.add_cylinder_part(pts[i], pts[i + 1], r0, max(0.012, r1), {}, 'GlowCyan' if i % 2 == 0 else 'GlowGold', segs=5, bevel=0.0)
    # Branch fork
    cb.add_cylinder_part(pts[2], pts[2] + Vector((-0.34, 0.36, 0.06)), 0.055, 0.010, {}, 'GlowGold', segs=5, bevel=0.0)
    cb.add_cylinder_part(pts[3], pts[3] + Vector((0.36, 0.28, -0.05)), 0.050, 0.010, {}, 'GlowCyan', segs=5, bevel=0.0)
    o = _build_static_object(cb, coll)
    _export_vfx('LightningBolt', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 17. ArcaneStar (Arcanus's 3D crystal-ringed homing arcane orb!)
    cb = CharacterBuilder('ArcaneStar', mats)
    cb.add_crystal_part((0, 0, 0), (0.28, 0.28, 0.42), (0, 0, 0), {}, 'GlowCyan', segs=6)
    cb.add_torus_ring((0, 0, 0), 0.44, 0.035, (math.radians(38), math.radians(24), 0), {}, 'GoldMetal', major_segs=24, minor_segs=8)
    cb.add_torus_ring((0, 0, 0), 0.36, 0.025, (math.radians(-42), math.radians(55), 0), {}, 'GlowCyan', major_segs=22, minor_segs=8)
    o = _build_static_object(cb, coll)
    _export_vfx('ArcaneStar', o, manifest)
    all_objs.append(o)

    # 18. RailSlug (Vector's sleek 3D hyper-velocity lime railgun plasma dart along +X!)
    cb = CharacterBuilder('RailSlug', mats)
    cb.add_cylinder_part((-0.48, 0, 0), (0.14, 0, 0), 0.028, 0.062, {}, 'DarkIron', segs=8, bevel=0.004)
    cb.add_cylinder_part((0.12, 0, 0), (0.64, 0, 0), 0.064, 0.006, {}, 'GlowLime', segs=6)
    for k in range(3):
        a = k * (2.0 * math.pi / 3.0)
        cb.add_cylinder_part((-0.38, math.cos(a) * 0.04, math.sin(a) * 0.04),
                             (-0.52, math.cos(a) * 0.16, math.sin(a) * 0.16), 0.028, 0.008, {}, 'GlowLime', segs=4)
    o = _build_static_object(cb, coll)
    _export_vfx('RailSlug', o, manifest, face_2d_camera=True)
    all_objs.append(o)

    # 19. RageSpikes (Berserk's crimson-fire radial fury spikes burst!)
    cb = CharacterBuilder('RageSpikes', mats)
    cb.add_torus_ring((0, 0, 0.08), 0.95, 0.075, (0, 0, 0), {}, 'GlowCrimson', major_segs=24, minor_segs=8)
    for k in range(10):
        a = k * (2.0 * math.pi / 10.0)
        base = Vector((math.cos(a) * 0.85, math.sin(a) * 0.85, 0.0))
        tip = Vector((math.cos(a) * 1.45, math.sin(a) * 1.45, 0.92 + (k % 2) * 0.45))
        cb.add_cylinder_part(base, tip, 0.15, 0.012, {}, 'GlowCrimson' if k % 2 == 0 else 'GlowFire', segs=5, bevel=0.0)
    o = _build_static_object(cb, coll)
    _export_vfx('RageSpikes', o, manifest)
    all_objs.append(o)

    # Spread out all VFX meshes in the .blend scene for easy Blender inspection, then save .blend!
    for idx, o in enumerate(all_objs):
        col = idx % 5
        row = idx // 5
        o.location = Vector((col * 2.2 - 4.4, row * 2.4, 0.0))

    blend_path = os.path.join(HERE, 'smash_vfx.blend')
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    write_materials_manifest(os.path.join(UNITY_VFX_DIR, 'materials.json'), manifest)
    print(f"[VFX] Saved {blend_path} and exported {len(all_objs)} VFX meshes in {time.time() - t0:.1f}s!")


if __name__ == '__main__':
    main()
