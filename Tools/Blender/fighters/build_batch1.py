r"""
build_batch1.py - Builds, rigs, animates (14 skeletal clips each) and exports to Unity FBX
the first 5 remaining Smash fighters: Titan, Spark, Arcanus, Phantom, Valkyrie.

Run:
  "F:\Steam\steamapps\common\Blender\blender.exe" --background --factory-startup --python "f:\007\Tools\Blender\fighters\build_batch1.py"
"""
import math
import os
import sys
import time
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
COMMON = os.path.join(HERE, 'common')
for p in (HERE, COMMON):
    if p not in sys.path:
        sys.path.insert(0, p)

from fighter_core import (
    CharacterBuilder,
    clear_scene,
    create_materials,
    ellipse_ring,
    export_fighter_fbx,
    write_materials_manifest,
)
from fighter_rig import build_armature, get_skeleton_joints
from fighter_body import (
    build_base_arms,
    build_base_legs,
    build_base_torso,
    build_cape,
    build_jetpack,
    build_orbs,
    build_ribbons,
    build_wings,
)
from fighter_anim import build_all_animations

UNITY_FIGHTERS_DIR = r"F:\007\Assets\_Game\Resources\Smash\Fighters"


def _weapon_frame(j, bone='Weapon_R'):
    p0 = j[bone]
    p_tip = j[f'{bone}_Tip']
    u_v = (p_tip - p0).normalized()
    edge_hint = Vector((0.0, -0.3, -1.0)).normalized()
    r_v = u_v.cross(edge_hint).normalized()
    e_v = r_v.cross(u_v).normalized()
    return p0, u_v, r_v, e_v


def _save_and_export(name, arm_obj, mesh_objs, manifest):
    out_blend_dir = os.path.join(HERE, name.lower())
    os.makedirs(out_blend_dir, exist_ok=True)
    blend_path = os.path.join(out_blend_dir, f'{name.lower()}.blend')
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    unity_dir = os.path.join(UNITY_FIGHTERS_DIR, name)
    fbx_path = os.path.join(unity_dir, f'{name}.fbx')
    mat_json_path = os.path.join(unity_dir, 'materials.json')

    export_fighter_fbx(arm_obj, mesh_objs, fbx_path)
    write_materials_manifest(mat_json_path, manifest)

    v_tot = sum(len(o.data.vertices) for o in mesh_objs if o)
    f_tot = sum(len(o.data.polygons) for o in mesh_objs if o)
    print(f"[{name}] Saved {blend_path} & exported {fbx_path} | Verts={v_tot}, Polys={f_tot}, Bones={len(arm_obj.data.bones)}")


# ==============================================================================
# 1. TITAN - Heavy Assault Juggernaut with Jet Hammer
# ==============================================================================

def build_titan():
    clear_scene()
    coll = bpy.data.collections.new('Titan')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Titan', {
        'ArmorMain':   dict(color=(0.23, 0.26, 0.31), metallic=0.80, roughness=0.30, coat=0.35, bump=(160, 0.04, 0.05)),
        'ArmorAccent': dict(color=(0.94, 0.44, 0.07), metallic=0.45, roughness=0.26, coat=0.60, bump=(140, 0.03, 0.03)),
        'MetalTrim':   dict(color=(0.46, 0.50, 0.56), metallic=0.94, roughness=0.24, bump=(220, 0.03, 0.04)),
        'Undersuit':   dict(color=(0.08, 0.09, 0.11), metallic=0.12, roughness=0.66, bump=(340, 0.06, 0.05)),
        'Cloth':       dict(color=(0.14, 0.15, 0.18), metallic=0.05, roughness=0.78),
        'Glow':        dict(color=(1.00, 0.72, 0.12), metallic=0.0, roughness=0.10, emission=(1.00, 0.72, 0.12), emission_strength=5.2, unity_emission_mult=3.8),
        'WeaponBlade': dict(color=(0.28, 0.31, 0.36), metallic=0.92, roughness=0.22, bump=(180, 0.04, 0.04)),
        'WeaponGlow':  dict(color=(1.00, 0.52, 0.08), metallic=0.0, roughness=0.08, emission=(1.00, 0.52, 0.08), emission_strength=6.5, unity_emission_mult=4.4),
    })

    w, ls = 1.22, 1.24
    j = get_skeleton_joints(width_scale=w, has_tassets=True)
    arm_obj = build_armature('Titan', j, coll)

    cb = CharacterBuilder('Titan_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=True, chest_style='heavy_reactor')
    build_jetpack(cb, j, w=w, style='titan')
    build_base_arms(cb, j, ls=ls, pauldron_style='juggernaut', gauntlet_style='heavy')
    build_base_legs(cb, j, ls=ls, heavy_boots=True)

    # Heavy Juggernaut Helmet (angular visor brow, reinforced jaw, amber optic slit)
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.645))
    cb.add_beveled_box(hc, (0.23, 0.26, 0.24), (0, 0, 0), hw, 'ArmorMain', bevel=0.024, taper_top=(0.90, 0.90))
    cb.add_beveled_box(hc + Vector((0, -0.045, 0.085)), (0.26, 0.21, 0.075), (math.radians(-10), 0, 0), hw, 'ArmorAccent', bevel=0.014)
    cb.add_beveled_box(hc + Vector((0, -0.128, 0.014)), (0.19, 0.042, 0.042), (0, 0, 0), hw, 'Glow', bevel=0.006)
    cb.add_beveled_box(hc + Vector((0, -0.105, -0.072)), (0.20, 0.11, 0.095), (math.radians(12), 0, 0), hw, 'MetalTrim', bevel=0.012, taper_bot=(0.82, 0.85))
    for sign in (-1, 1):
        cb.add_cylinder_part(hc + Vector((sign * 0.118, 0.0, 0.01)), hc + Vector((sign * 0.145, 0.0, 0.01)),
                             0.045, 0.036, hw, 'MetalTrim', segs=12, bevel=0.004)
    cb.add_beveled_box(hc + Vector((0, 0.01, 0.135)), (0.065, 0.19, 0.035), (0, 0, 0), hw, 'MetalTrim', bevel=0.006)
    body_obj = cb.build_object(arm_obj, coll)

    # Massive Industrial Jet Hammer
    cw = CharacterBuilder('Titan_JetHammer', mats)
    ww = {'Weapon_R': 1.0}
    p0, u_v, r_v, e_v = _weapon_frame(j, 'Weapon_R')
    # Long reinforced titanium haft
    cw.add_cylinder_part(p0 - u_v * 0.34, p0 + u_v * 0.94, 0.028, 0.032, ww, 'MetalTrim', segs=16, bevel=0.004)
    cw.add_cylinder_part(p0 - u_v * 0.38, p0 - u_v * 0.32, 0.044, 0.038, ww, 'ArmorAccent', segs=12, bevel=0.004)
    # Grip bands
    for d in (-0.12, 0.04, 0.22):
        cw.add_cylinder_part(p0 + u_v * d, p0 + u_v * (d + 0.06), 0.036, 0.036, ww, 'Undersuit', segs=16, bevel=0.002)
    # Massive Hammer Head at tip (oriented along e_v: front strike face + rear jet thruster!)
    hc_w = p0 + u_v * 1.02
    rot_m = (Vector((0, 0, 0)))
    # Build hammer head using clean loft along e_v (strike axis)
    h_rings = []
    for t_e, rx, rz in [(-0.28, 0.12, 0.12), (-0.22, 0.165, 0.165), (0.0, 0.178, 0.175), (0.22, 0.182, 0.180), (0.28, 0.165, 0.165)]:
        c = hc_w + e_v * t_e
        pts = ellipse_ring(rx, rz, segs=16, squircle=0.72)
        h_rings.append([c + r_v * px + u_v * py for (px, py) in pts])
    cw.add_loft(h_rings, [ww] * len(h_rings), 'WeaponBlade', cap_start=True, cap_end=True, smooth=False)
    # Blazing orange strike plate on front (+e_v)
    f_rings = []
    for t_e, rx, rz in [(0.26, 0.175, 0.175), (0.34, 0.188, 0.185), (0.37, 0.160, 0.158)]:
        c = hc_w + e_v * t_e
        pts = ellipse_ring(rx, rz, segs=16, squircle=0.76)
        f_rings.append([c + r_v * px + u_v * py for (px, py) in pts])
    cw.add_loft(f_rings, [ww] * len(f_rings), 'ArmorAccent', cap_start=True, cap_end=True, smooth=False)
    # Glowing impact vents on hammer flanks
    for side_s in (-1, 1):
        cw.add_cylinder_part(hc_w + r_v * (side_s * 0.175) - u_v * 0.05, hc_w + r_v * (side_s * 0.175) + u_v * 0.05,
                             0.048, 0.048, ww, 'WeaponGlow', segs=10, bevel=0.003)
    # Rear rocket jet thruster nozzle (-e_v)
    cw.add_cylinder_part(hc_w - e_v * 0.27, hc_w - e_v * 0.42, 0.115, 0.145, ww, 'MetalTrim', segs=16, bevel=0.004)
    cw.add_cylinder_part(hc_w - e_v * 0.39, hc_w - e_v * 0.44, 0.115, 0.105, ww, 'WeaponGlow', segs=16, bevel=0.002)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Titan', style='hammer', w=w)
    _save_and_export('Titan', arm_obj, [body_obj, weapon_obj], manifest)


# ==============================================================================
# 2. SPARK - Agile Lightning Acrobat with Twin Shock Gauntlets
# ==============================================================================

def build_spark():
    clear_scene()
    coll = bpy.data.collections.new('Spark')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Spark', {
        'ArmorMain':   dict(color=(0.13, 0.17, 0.28), metallic=0.55, roughness=0.30, coat=0.40, bump=(180, 0.03, 0.04)),
        'ArmorAccent': dict(color=(1.00, 0.80, 0.10), metallic=0.42, roughness=0.22, coat=0.65, bump=(160, 0.02, 0.03)),
        'MetalTrim':   dict(color=(0.45, 0.50, 0.60), metallic=0.90, roughness=0.24),
        'Undersuit':   dict(color=(0.08, 0.09, 0.14), metallic=0.10, roughness=0.62, bump=(340, 0.05, 0.05)),
        'Cloth':       dict(color=(0.16, 0.20, 0.34), metallic=0.0, roughness=0.80),
        'Skin':        dict(color=(0.94, 0.78, 0.66), metallic=0.0, roughness=0.48),
        'Glow':        dict(color=(0.18, 0.95, 1.00), metallic=0.0, roughness=0.08, emission=(0.18, 0.95, 1.00), emission_strength=5.6, unity_emission_mult=4.0),
        'WeaponBlade': dict(color=(0.95, 0.76, 0.12), metallic=0.75, roughness=0.22),
        'WeaponGlow':  dict(color=(0.22, 0.96, 1.00), metallic=0.0, roughness=0.08, emission=(0.22, 0.96, 1.00), emission_strength=6.8, unity_emission_mult=4.5),
    })

    w, ls = 0.90, 0.90
    j = get_skeleton_joints(width_scale=w, has_ribbons=True, has_weapon_l=True, has_tassets=False)
    arm_obj = build_armature('Spark', j, coll)

    cb = CharacterBuilder('Spark_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=False, chest_style='standard')
    build_base_arms(cb, j, ls=ls, pauldron_style='sleek', gauntlet_style='shock')
    build_base_legs(cb, j, ls=ls, power_boots=True)
    build_ribbons(cb, j, mat_l='Glow', mat_r='ArmorAccent')

    # Stylized Head + Spiky Cyber Hair + Glowing Cyan Speed Goggles!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.638))
    cb.add_sphere_part(hc, (0.098, 0.112, 0.118), (0, 0, 0), hw, 'Skin', segs=22, rings=14)
    # Sleek lower jaw collar / headset
    cb.add_beveled_box(hc + Vector((0, -0.045, -0.075)), (0.145, 0.12, 0.055), (math.radians(8), 0, 0), hw, 'ArmorMain', bevel=0.010)
    # Headband holding ribbons
    cb.add_torus_ring(hc + Vector((0, 0.004, 0.040)), 0.112, 0.018, (math.radians(-10), 0, 0), hw, 'ArmorAccent', major_segs=24, minor_segs=8)
    # Glowing Cyber Speed Goggles over eyes!
    cb.add_beveled_box(hc + Vector((0, -0.098, 0.016)), (0.205, 0.068, 0.066), (0, 0, 0), hw, 'ArmorMain', bevel=0.014)
    cb.add_beveled_box(hc + Vector((0, -0.122, 0.016)), (0.175, 0.028, 0.046), (0, 0, 0), hw, 'Glow', bevel=0.008)
    # Dynamic swept spiky hair tufts!
    spikes = [
        ((0.0, 0.03, 0.145), (0.095, 0.14, 0.085), (-26, 0, 0), 'ArmorMain'),
        ((0.0, 0.10, 0.145), (0.070, 0.15, 0.070), (-42, 0, 0), 'ArmorAccent'),
        ((0.075, 0.06, 0.115), (0.065, 0.13, 0.065), (-32, -24, 18), 'ArmorMain'),
        ((-0.075, 0.06, 0.115), (0.065, 0.13, 0.065), (-32, 24, -18), 'ArmorMain'),
        ((0.045, 0.11, 0.065), (0.055, 0.12, 0.055), (-52, -16, 12), 'ArmorAccent'),
        ((-0.045, 0.11, 0.065), (0.055, 0.12, 0.055), (-52, 16, -12), 'ArmorAccent'),
    ]
    for pos, sz, rot, mname in spikes:
        cb.add_beveled_box(hc + Vector(pos), sz, tuple(math.radians(a) for a in rot), hw, mname,
                           bevel=0.010, taper_top=(0.25, 0.25), taper_bot=(1.1, 1.1))
    body_obj = cb.build_object(arm_obj, coll)

    # Subtle glowing plasma arc rings on Weapon_R & Weapon_L sockets for combat punch glow
    cw = CharacterBuilder('Spark_ShockArcs', mats)
    for wb in ('Weapon_R', 'Weapon_L'):
        p0, u_v, r_v, e_v = _weapon_frame(j, wb)
        cw.add_torus_ring(p0 + u_v * 0.04, 0.088, 0.014, (0, 0, 0), {wb: 1.0}, 'WeaponGlow', major_segs=18, minor_segs=8)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Spark', style='brawler', w=w)
    _save_and_export('Spark', arm_obj, [body_obj, weapon_obj], manifest)


# ==============================================================================
# 3. ARCANUS - Battle Technomage with Arcane Staff, Hood, Cape, Halo & Orbs
# ==============================================================================

def build_arcanus():
    clear_scene()
    coll = bpy.data.collections.new('Arcanus')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Arcanus', {
        'ArmorMain':   dict(color=(0.18, 0.11, 0.34), metallic=0.62, roughness=0.28, coat=0.50, bump=(160, 0.03, 0.04)),
        'ArmorAccent': dict(color=(0.76, 0.22, 1.00), metallic=0.45, roughness=0.22, coat=0.65),
        'MetalTrim':   dict(color=(0.90, 0.72, 0.28), metallic=0.95, roughness=0.20),
        'Undersuit':   dict(color=(0.07, 0.05, 0.13), metallic=0.10, roughness=0.68, bump=(360, 0.06, 0.05)),
        'Cloth':       dict(color=(0.22, 0.12, 0.42), metallic=0.0, roughness=0.84, sheen=0.15, bump=(420, 0.08, 0.05)),
        'Glow':        dict(color=(0.26, 0.92, 1.00), metallic=0.0, roughness=0.08, emission=(0.26, 0.92, 1.00), emission_strength=5.4, unity_emission_mult=3.9),
        'WeaponBlade': dict(color=(0.24, 0.16, 0.42), metallic=0.85, roughness=0.22),
        'WeaponGlow':  dict(color=(0.78, 0.30, 1.00), metallic=0.0, roughness=0.08, emission=(0.78, 0.30, 1.00), emission_strength=6.8, unity_emission_mult=4.5),
    })

    w, ls = 0.94, 0.92
    j = get_skeleton_joints(width_scale=w, has_cape=True, has_halo=True, halo_back=False, has_orbs=True, has_tassets=True)
    arm_obj = build_armature('Arcanus', j, coll)

    cb = CharacterBuilder('Arcanus_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=False, cloth_skirt=True, chest_style='diamond')
    build_base_arms(cb, j, ls=ls, pauldron_style='layered')
    build_base_legs(cb, j, ls=ls)
    build_cape(cb, j, width_top=0.22, width_bot=0.38, tattered=False, mat='Cloth', trim_mat='MetalTrim')
    build_orbs(cb, j, radius=0.072, style='arcane')

    # Mystic Technomage Hood + Shadowed Face + Glowing Eyes + Floating Halo Crown!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.640))
    cb.add_sphere_part(hc, (0.092, 0.102, 0.110), (0, 0, 0), hw, 'Undersuit', segs=20, rings=12)
    # Glowing arcane eyes peering from shadow
    for sign in (-1, 1):
        cb.add_sphere_part(hc + Vector((sign * 0.036, -0.096, 0.012)), (0.022, 0.016, 0.014), (0, 0, 0), hw, 'Glow', segs=12, rings=8)
    # Sculpted deep wizard/technomage hood loft
    hood_rings = []
    for dz, rx, ry, yoff in [
        (-0.10, 0.135, 0.145, 0.005),
        (-0.02, 0.142, 0.155, -0.005),
        (0.06,  0.140, 0.155, 0.002),
        (0.13,  0.115, 0.140, 0.035),
        (0.17,  0.065, 0.095, 0.105),
        (0.15,  0.020, 0.032, 0.185),
    ]:
        pts = ellipse_ring(rx, ry, segs=24, squircle=0.18, front_bias=0.12)
        hood_rings.append([Vector((px, py + yoff, hc.z + dz)) for (px, py) in pts])
    cb.add_loft(hood_rings, [hw] * len(hood_rings), 'Cloth', cap_start=True, cap_end=True, smooth=True)
    # Golden rune trim around hood brow
    cb.add_torus_ring(hc + Vector((0, -0.115, 0.02)), 0.125, 0.014, (math.radians(82), 0, 0), hw, 'MetalTrim', major_segs=24, minor_segs=8)
    # Floating Halo Crown bound to Halo bone!
    cb.add_torus_ring(j['Halo'], 0.145, 0.014, (0, 0, 0), {'Halo': 1.0}, 'Glow', major_segs=28, minor_segs=8)
    for k in range(6):
        a = k * math.pi / 3.0
        cb.add_crystal_part(j['Halo'] + Vector((math.cos(a) * 0.145, math.sin(a) * 0.145, 0.025)),
                            (0.014, 0.014, 0.038), (0, 0, a), {'Halo': 1.0}, 'MetalTrim', segs=4)
    body_obj = cb.build_object(arm_obj, coll)

    # Ornate Arcane Staff
    cw = CharacterBuilder('Arcanus_Staff', mats)
    ww = {'Weapon_R': 1.0}
    p0, u_v, r_v, e_v = _weapon_frame(j, 'Weapon_R')
    cw.add_cylinder_part(p0 - u_v * 0.68, p0 + u_v * 0.96, 0.022, 0.026, ww, 'WeaponBlade', segs=16, bevel=0.003)
    cw.add_cylinder_part(p0 - u_v * 0.72, p0 - u_v * 0.65, 0.030, 0.014, ww, 'MetalTrim', segs=12)
    cw.add_cylinder_part(p0 + u_v * 0.88, p0 + u_v * 0.98, 0.044, 0.032, ww, 'MetalTrim', segs=14, bevel=0.004)
    # Twin golden crescent prongs framing levitating arcane crystal!
    head_c = p0 + u_v * 1.14
    for sign in (-1, 1):
        p_a = p0 + u_v * 0.96 + r_v * (sign * 0.04)
        p_b = head_c + r_v * (sign * 0.13)
        p_c = p0 + u_v * 1.32 + r_v * (sign * 0.06)
        cw.add_cylinder_part(p_a, p_b, 0.020, 0.018, ww, 'MetalTrim', segs=10)
        cw.add_cylinder_part(p_b, p_c, 0.018, 0.008, ww, 'MetalTrim', segs=10)
    # Faceted crystal aligned strictly along staff axis u_v!
    c_rings = []
    for t, rad in [(-0.14, 0.004), (0.0, 0.068), (0.155, 0.004)]:
        c = head_c + u_v * t
        pts = ellipse_ring(rad, rad, segs=6)
        c_rings.append([c + r_v * px + e_v * py for (px, py) in pts])
    cw.add_loft(c_rings, [ww] * len(c_rings), 'WeaponGlow', cap_start=True, cap_end=True, smooth=False)
    cw.add_cylinder_part(head_c - u_v * 0.012, head_c + u_v * 0.012, 0.115, 0.115, ww, 'Glow', segs=18, bevel=0.002)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Arcanus', style='staff', w=w)
    _save_and_export('Arcanus', arm_obj, [body_obj, weapon_obj], manifest)


# ==============================================================================
# 4. PHANTOM - Spectral Scythe Reaper with Skull Mask, Horns & Tattered Cape
# ==============================================================================

def build_phantom():
    clear_scene()
    coll = bpy.data.collections.new('Phantom')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Phantom', {
        'ArmorMain':   dict(color=(0.08, 0.09, 0.13), metallic=0.76, roughness=0.28, coat=0.45, bump=(160, 0.04, 0.04)),
        'ArmorAccent': dict(color=(0.10, 0.72, 0.48), metallic=0.52, roughness=0.24, coat=0.60),
        'MetalTrim':   dict(color=(0.30, 0.36, 0.40), metallic=0.92, roughness=0.22),
        'Undersuit':   dict(color=(0.045, 0.052, 0.070), metallic=0.08, roughness=0.70, bump=(360, 0.06, 0.05)),
        'Cloth':       dict(color=(0.07, 0.09, 0.12), metallic=0.0, roughness=0.86, bump=(440, 0.10, 0.05)),
        'Skull':       dict(color=(0.82, 0.88, 0.86), metallic=0.15, roughness=0.35, coat=0.25),
        'Glow':        dict(color=(0.14, 1.00, 0.62), metallic=0.0, roughness=0.08, emission=(0.14, 1.00, 0.62), emission_strength=5.8, unity_emission_mult=4.2),
        'WeaponBlade': dict(color=(0.14, 0.18, 0.22), metallic=0.94, roughness=0.16),
        'WeaponGlow':  dict(color=(0.16, 1.00, 0.66), metallic=0.0, roughness=0.08, emission=(0.16, 1.00, 0.66), emission_strength=7.0, unity_emission_mult=4.6),
    })

    w, ls = 0.92, 0.90
    j = get_skeleton_joints(width_scale=w, has_cape=True, has_tassets=True)
    arm_obj = build_armature('Phantom', j, coll)

    cb = CharacterBuilder('Phantom_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=False, cloth_skirt=True, chest_style='standard')
    build_base_arms(cb, j, ls=ls, pauldron_style='layered')
    build_base_legs(cb, j, ls=ls)
    build_cape(cb, j, width_top=0.22, width_bot=0.40, tattered=True, mat='Cloth', trim_mat='ArmorAccent')

    # Spectral Reaper Hood + Sculpted Skull Mask + Glowing Mint Eyes + Twin Swept Horns!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.640))
    cb.add_sphere_part(hc, (0.090, 0.102, 0.112), (0, 0, 0), hw, 'Undersuit', segs=20, rings=12)
    # Sculpted Skull Faceplate
    cb.add_beveled_box(hc + Vector((0, -0.095, -0.010)), (0.145, 0.068, 0.155), (math.radians(6), 0, 0), hw, 'Skull',
                       bevel=0.018, taper_top=(1.05, 0.95), taper_bot=(0.68, 0.85))
    # Cheekbone cutouts + glowing emerald eyes!
    for sign in (-1, 1):
        cb.add_sphere_part(hc + Vector((sign * 0.036, -0.122, 0.018)), (0.025, 0.018, 0.018), (0, 0, 0), hw, 'Glow', segs=12, rings=8)
    # Reaper Hood wrapping head
    hood_rings = []
    for dz, rx, ry, yoff in [
        (-0.09, 0.132, 0.142, 0.008),
        (0.00,  0.142, 0.152, 0.000),
        (0.08,  0.136, 0.148, 0.010),
        (0.14,  0.095, 0.120, 0.055),
        (0.15,  0.032, 0.048, 0.145),
    ]:
        pts = ellipse_ring(rx, ry, segs=22, squircle=0.22)
        hood_rings.append([Vector((px, py + yoff, hc.z + dz)) for (px, py) in pts])
    cb.add_loft(hood_rings, [hw] * len(hood_rings), 'Cloth', cap_start=True, cap_end=True, smooth=True)
    # Twin curved spectral horns erupting from hood sides!
    for sign in (-1, 1):
        h_rings = []
        for k in range(10):
            t = k / 9.0
            hx = 0.075 + 0.125 * (t ** 0.9)
            hy = -0.02 + 0.11 * (t ** 1.3)
            hz = 0.08 + 0.24 * (t ** 1.15)
            rad = 0.022 * (1.0 - 0.86 * t)
            c = hc + Vector((sign * hx, hy, hz))
            pts = ellipse_ring(rad, rad * 1.2, segs=8)
            h_rings.append([c + Vector((px, py, 0)) for (px, py) in pts])
        cb.add_loft(h_rings, [hw] * len(h_rings), 'ArmorAccent', cap_start=True, cap_end=True, smooth=False)
    body_obj = cb.build_object(arm_obj, coll)

    # Massive Curved Spectral Reaper Scythe!
    cw = CharacterBuilder('Phantom_Scythe', mats)
    ww = {'Weapon_R': 1.0}
    p0, u_v, r_v, e_v = _weapon_frame(j, 'Weapon_R')
    # Long polearm shaft
    cw.add_cylinder_part(p0 - u_v * 0.62, p0 + u_v * 1.18, 0.020, 0.024, ww, 'MetalTrim', segs=14, bevel=0.003)
    cw.add_cylinder_part(p0 + u_v * 1.06, p0 + u_v * 1.24, 0.045, 0.036, ww, 'ArmorMain', segs=10, bevel=0.004)
    cw.add_cylinder_part(p0 + u_v * 1.14, p0 + u_v * 1.20, 0.052, 0.052, ww, 'Glow', segs=10, bevel=0.002)
    # Sweeping curved scythe blade extending along +e_v and curving back down (-u_v)!
    n_seg = 16
    spine_rings, edge_rings = [], []
    base_c = p0 + u_v * 1.18
    for k in range(n_seg):
        t = k / (n_seg - 1)
        # Graceful wide crescent arc
        dist_e = 0.06 + 0.82 * math.sin(t * math.pi * 0.62)
        drop_u = 0.08 * math.sin(t * math.pi * 0.45) - 0.42 * (t ** 2.1)
        taper = 1.0 if t < 0.72 else max(0.06, 1.0 - ((t - 0.72) / 0.28) ** 1.3)
        bw = 0.085 * (1.0 - 0.25 * t) * taper
        ew = 0.058 * (1.0 - 0.20 * t) * taper
        th = 0.011 * (1.0 - 0.35 * t) * max(0.25, taper)
        c = base_c + e_v * dist_e + u_v * drop_u
        spine_rings.append([
            c + u_v * bw - r_v * th, c + u_v * bw + r_v * th,
            c + r_v * th, c - r_v * th,
        ])
        edge_rings.append([
            c - r_v * (th * 0.8), c + r_v * (th * 0.8),
            c - u_v * ew,
        ])
    cw.add_loft(spine_rings, [ww] * n_seg, 'WeaponBlade', cap_start=True, cap_end=True, smooth=False)
    cw.add_loft(edge_rings, [ww] * n_seg, 'WeaponGlow', cap_start=True, cap_end=True, smooth=False)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Phantom', style='scythe', w=w)
    _save_and_export('Phantom', arm_obj, [body_obj, weapon_obj], manifest)


# ==============================================================================
# 5. VALKYRIE - Winged Plasma Paladin with Articulated Wings & Energy Spear
# ==============================================================================

def build_valkyrie():
    clear_scene()
    coll = bpy.data.collections.new('Valkyrie')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Valkyrie', {
        'ArmorMain':   dict(color=(0.90, 0.92, 0.96), metallic=0.45, roughness=0.22, coat=0.75, bump=(160, 0.02, 0.02)),
        'ArmorAccent': dict(color=(0.96, 0.72, 0.16), metallic=0.94, roughness=0.20, coat=0.35, bump=(190, 0.02, 0.03)),
        'MetalTrim':   dict(color=(0.76, 0.80, 0.88), metallic=0.94, roughness=0.18),
        'Undersuit':   dict(color=(0.14, 0.17, 0.24), metallic=0.15, roughness=0.58, bump=(340, 0.05, 0.04)),
        'Cloth':       dict(color=(0.86, 0.88, 0.94), metallic=0.0, roughness=0.78),
        'Glow':        dict(color=(0.20, 0.88, 1.00), metallic=0.0, roughness=0.08, emission=(0.20, 0.88, 1.00), emission_strength=5.2, unity_emission_mult=3.8),
        'WeaponBlade': dict(color=(0.94, 0.74, 0.22), metallic=0.95, roughness=0.18),
        'WeaponGlow':  dict(color=(0.22, 0.92, 1.00), metallic=0.0, roughness=0.06, emission=(0.22, 0.92, 1.00), emission_strength=6.8, unity_emission_mult=4.6),
    })

    w, ls = 0.95, 0.94
    j = get_skeleton_joints(width_scale=w, has_wings=True, has_tassets=True)
    arm_obj = build_armature('Valkyrie', j, coll)

    cb = CharacterBuilder('Valkyrie_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=False, chest_style='diamond')
    build_base_arms(cb, j, ls=ls, pauldron_style='winged')
    build_base_legs(cb, j, ls=ls)
    build_wings(cb, j)

    # Radiant Winged Valkyrie Battle Helm!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.640))
    cb.add_sphere_part(hc, (0.105, 0.118, 0.122), (0, 0, 0), hw, 'ArmorMain', segs=24, rings=14)
    # Sleek cyan visor + golden brow diadem
    cb.add_beveled_box(hc + Vector((0, -0.105, 0.008)), (0.185, 0.052, 0.048), (0, 0, 0), hw, 'Glow', bevel=0.008)
    cb.add_beveled_box(hc + Vector((0, -0.105, 0.048)), (0.195, 0.065, 0.036), (math.radians(-14), 0, 0), hw, 'ArmorAccent', bevel=0.006)
    # Tall golden Valkyrie crest plume
    cb.add_beveled_box(hc + Vector((0, 0.010, 0.142)), (0.028, 0.24, 0.088), (math.radians(-10), 0, 0), hw, 'ArmorAccent',
                       bevel=0.006, taper_top=(0.35, 0.85))
    # Twin golden side helmet wings swept upward-back!
    for sign in (-1, 1):
        for tier in range(2):
            cb.add_beveled_box(
                hc + Vector((sign * (0.135 + tier * 0.035), 0.03 + tier * 0.035, 0.06 + tier * 0.055)),
                (0.16 - tier * 0.03, 0.018, 0.065 - tier * 0.01),
                (math.radians(12), sign * math.radians(-28 - tier * 10), sign * math.radians(-28)),
                hw, 'ArmorAccent', bevel=0.004, taper_top=(0.35, 0.6)
            )
    body_obj = cb.build_object(arm_obj, coll)

    # Ornate Winged Plasma Spear!
    cw = CharacterBuilder('Valkyrie_Spear', mats)
    ww = {'Weapon_R': 1.0}
    p0, u_v, r_v, e_v = _weapon_frame(j, 'Weapon_R')
    cw.add_cylinder_part(p0 - u_v * 0.66, p0 + u_v * 0.96, 0.020, 0.022, ww, 'WeaponBlade', segs=16, bevel=0.003)
    cw.add_cylinder_part(p0 - u_v * 0.78, p0 - u_v * 0.64, 0.008, 0.024, ww, 'MetalTrim', segs=12)
    # Golden winged spear crossguard
    guard_c = p0 + u_v * 0.96
    for sign in (-1, 1):
        cw.add_cylinder_part(guard_c, guard_c + r_v * (sign * 0.16) + u_v * 0.09, 0.028, 0.008, ww, 'ArmorAccent', segs=8)
    cw.add_sphere_part(guard_c, 0.042, (0, 0, 0), ww, 'ArmorAccent', segs=12, rings=8)
    # Blazing elongated plasma spearhead!
    sp_rings = []
    for t, rx, re in [(0.0, 0.038, 0.020), (0.22, 0.068, 0.028), (0.65, 0.044, 0.018), (1.0, 0.004, 0.004)]:
        c = guard_c + u_v * (0.04 + t * 0.68)
        sp_rings.append([c + r_v * rx, c + e_v * re, c - r_v * rx, c - e_v * re])
    cw.add_loft(sp_rings, [ww] * len(sp_rings), 'WeaponGlow', cap_start=True, cap_end=True, smooth=False)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Valkyrie', style='spear', w=w)
    _save_and_export('Valkyrie', arm_obj, [body_obj, weapon_obj], manifest)


def main():
    t0 = time.time()
    for fn in (build_titan, build_spark, build_arcanus, build_phantom, build_valkyrie):
        fn()
    print(f"[Batch 1] Built & exported all 5 fighters in {time.time() - t0:.1f}s!")


if __name__ == '__main__':
    main()
