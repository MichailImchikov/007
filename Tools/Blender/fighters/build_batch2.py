r"""
build_batch2.py - Builds, rigs, animates (14 skeletal clips each) and exports to Unity FBX
the remaining 5 Smash fighters: Pyro, Frost, Vector, Chronos, Berserk.

Run:
  "F:\Steam\steamapps\common\Blender\blender.exe" --background --factory-startup --python "f:\007\Tools\Blender\fighters\build_batch2.py"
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
    build_scarf,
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
# 6. PYRO - Incendiary Hazmat Grenadier with Flame Cannon & Fuel Tanks
# ==============================================================================

def build_pyro():
    clear_scene()
    coll = bpy.data.collections.new('Pyro')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Pyro', {
        'ArmorMain':   dict(color=(0.15, 0.12, 0.14), metallic=0.68, roughness=0.34, coat=0.30, bump=(180, 0.05, 0.05)),
        'ArmorAccent': dict(color=(0.98, 0.30, 0.06), metallic=0.42, roughness=0.26, coat=0.65, bump=(140, 0.03, 0.03)),
        'MetalTrim':   dict(color=(0.38, 0.36, 0.38), metallic=0.92, roughness=0.28),
        'Undersuit':   dict(color=(0.07, 0.06, 0.07), metallic=0.10, roughness=0.70, bump=(360, 0.06, 0.05)),
        'Cloth':       dict(color=(0.16, 0.11, 0.10), metallic=0.0, roughness=0.82),
        'Glow':        dict(color=(1.00, 0.78, 0.14), metallic=0.0, roughness=0.08, emission=(1.00, 0.78, 0.14), emission_strength=5.6, unity_emission_mult=4.0),
        'WeaponBlade': dict(color=(0.20, 0.18, 0.20), metallic=0.90, roughness=0.26),
        'WeaponGlow':  dict(color=(1.00, 0.42, 0.06), metallic=0.0, roughness=0.08, emission=(1.00, 0.42, 0.06), emission_strength=7.0, unity_emission_mult=4.6),
    })

    w, ls = 1.08, 1.08
    j = get_skeleton_joints(width_scale=w, has_tassets=True)
    arm_obj = build_armature('Pyro', j, coll)

    cb = CharacterBuilder('Pyro_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=True, chest_style='heavy_reactor')
    build_jetpack(cb, j, w=w, style='pyro')
    build_base_arms(cb, j, ls=ls, pauldron_style='juggernaut', gauntlet_style='heavy')
    build_base_legs(cb, j, ls=ls, heavy_boots=True)

    # Industrial Hazmat Gas-Mask Helmet with Twin Molten Goggle Lenses & Respirator Snout!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.640))
    cb.add_sphere_part(hc, (0.118, 0.128, 0.126), (0, 0, 0), hw, 'ArmorMain', segs=22, rings=14)
    # Central armored mohawk vent ridge
    cb.add_beveled_box(hc + Vector((0, 0.0, 0.126)), (0.058, 0.22, 0.056), (0, 0, 0), hw, 'ArmorAccent', bevel=0.010)
    # Twin protruding circular gas-mask lenses with molten orange-gold glow!
    for sign in (-1, 1):
        lx = sign * 0.052
        cb.add_cylinder_part(hc + Vector((lx, -0.095, 0.018)), hc + Vector((lx, -0.138, 0.018)),
                             0.038, 0.036, hw, 'MetalTrim', segs=16, bevel=0.004)
        cb.add_cylinder_part(hc + Vector((lx, -0.132, 0.018)), hc + Vector((lx, -0.145, 0.018)),
                             0.029, 0.027, hw, 'Glow', segs=16, bevel=0.002)
        # Side filter canisters on cheeks
        cb.add_cylinder_part(hc + Vector((sign * 0.088, -0.082, -0.055)), hc + Vector((sign * 0.125, -0.118, -0.068)),
                             0.036, 0.038, hw, 'ArmorAccent', segs=14, bevel=0.005)
    # Central respirator snout
    cb.add_cylinder_part(hc + Vector((0, -0.095, -0.052)), hc + Vector((0, -0.155, -0.072)),
                         0.052, 0.040, hw, 'MetalTrim', segs=14, bevel=0.005)
    body_obj = cb.build_object(arm_obj, coll)

    # Heavy Plasma FlameCannon / Grenade Launcher!
    cw = CharacterBuilder('Pyro_FlameCannon', mats)
    ww = {'Weapon_R': 1.0}
    p0, u_v, r_v, e_v = _weapon_frame(j, 'Weapon_R')
    # Chunky receiver body (loft along u_v)
    c_rings = []
    for d, rx, re in [(-0.14, 0.085, 0.105), (0.05, 0.105, 0.122), (0.38, 0.098, 0.115), (0.44, 0.075, 0.088)]:
        c = p0 + u_v * d + e_v * 0.02
        pts = ellipse_ring(rx, re, segs=16, squircle=0.68)
        c_rings.append([c + r_v * px + e_v * py for (px, py) in pts])
    cw.add_loft(c_rings, [ww] * len(c_rings), 'ArmorMain', cap_start=True, cap_end=True, smooth=False)
    # Thick thermal barrel + perforated shroud + glowing molten igniter nozzle!
    cw.add_cylinder_part(p0 + u_v * 0.42, p0 + u_v * 0.94, 0.068, 0.066, ww, 'WeaponBlade', segs=16, bevel=0.004)
    cw.add_cylinder_part(p0 + u_v * 0.90, p0 + u_v * 1.04, 0.086, 0.094, ww, 'ArmorAccent', segs=16, bevel=0.006)
    cw.add_cylinder_part(p0 + u_v * 1.01, p0 + u_v * 1.07, 0.072, 0.064, ww, 'WeaponGlow', segs=16, bevel=0.002)
    # Underslung pilot flame tank & side pressurized drum
    cw.add_cylinder_part(p0 + u_v * 0.08 + r_v * 0.115, p0 + u_v * 0.44 + r_v * 0.115,
                         0.052, 0.052, ww, 'ArmorAccent', segs=14, bevel=0.006)
    cw.add_cylinder_part(p0 + u_v * 0.56 - e_v * 0.078, p0 + u_v * 0.96 - e_v * 0.078,
                         0.018, 0.018, ww, 'Glow', segs=10)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Pyro', style='cannon', w=w)
    _save_and_export('Pyro', arm_obj, [body_obj, weapon_obj], manifest)


# ==============================================================================
# 7. FROST - Cryo Knight with Glacial Crown Helm, Cape & Crystalline Halberd
# ==============================================================================

def build_frost():
    clear_scene()
    coll = bpy.data.collections.new('Frost')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Frost', {
        'ArmorMain':   dict(color=(0.11, 0.20, 0.34), metallic=0.72, roughness=0.24, coat=0.65, bump=(160, 0.03, 0.03)),
        'ArmorAccent': dict(color=(0.22, 0.58, 0.98), metallic=0.58, roughness=0.18, coat=0.80),
        'MetalTrim':   dict(color=(0.74, 0.84, 0.94), metallic=0.95, roughness=0.16),
        'Undersuit':   dict(color=(0.06, 0.10, 0.18), metallic=0.12, roughness=0.64),
        'Cloth':       dict(color=(0.12, 0.24, 0.44), metallic=0.0, roughness=0.80, sheen=0.20),
        'Glow':        dict(color=(0.45, 0.94, 1.00), metallic=0.0, roughness=0.08, emission=(0.45, 0.94, 1.00), emission_strength=5.4, unity_emission_mult=3.9),
        'WeaponBlade': dict(color=(0.28, 0.68, 0.98), metallic=0.50, roughness=0.12, coat=0.85),
        'WeaponGlow':  dict(color=(0.52, 0.96, 1.00), metallic=0.0, roughness=0.06, emission=(0.52, 0.96, 1.00), emission_strength=6.8, unity_emission_mult=4.5),
    })

    w, ls = 1.05, 1.05
    j = get_skeleton_joints(width_scale=w, has_cape=True, has_tassets=True)
    arm_obj = build_armature('Frost', j, coll)

    cb = CharacterBuilder('Frost_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=True, chest_style='diamond')
    build_base_arms(cb, j, ls=ls, pauldron_style='crystal', gauntlet_style='heavy')
    build_base_legs(cb, j, ls=ls, heavy_boots=True)
    build_cape(cb, j, width_top=0.25, width_bot=0.40, tattered=False, mat='Cloth', trim_mat='Glow')

    # Glacial Crowned Ice-Knight Helmet with 5 Crystal Spire Crown!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.642))
    cb.add_beveled_box(hc, (0.21, 0.24, 0.24), (0, 0, 0), hw, 'ArmorMain', bevel=0.020, taper_top=(0.90, 0.92), taper_bot=(0.82, 0.88))
    cb.add_beveled_box(hc + Vector((0, -0.118, 0.014)), (0.185, 0.036, 0.044), (0, 0, 0), hw, 'Glow', bevel=0.006)
    cb.add_beveled_box(hc + Vector((0, -0.105, -0.068)), (0.175, 0.095, 0.092), (math.radians(12), 0, 0), hw, 'MetalTrim', bevel=0.010, taper_bot=(0.76, 0.82))
    # Sharp Ice Crown Spires!
    cb.add_crystal_part(hc + Vector((0.0, -0.045, 0.195)), (0.036, 0.030, 0.145), (math.radians(-8), 0, 0), hw, 'Glow', segs=6)
    for sign in (-1, 1):
        cb.add_crystal_part(hc + Vector((sign * 0.075, -0.025, 0.165)), (0.028, 0.026, 0.115),
                            (math.radians(-6), sign * math.radians(-22), 0), hw, 'ArmorAccent', segs=6)
        cb.add_crystal_part(hc + Vector((sign * 0.112, 0.015, 0.135)), (0.024, 0.022, 0.088),
                            (math.radians(4), sign * math.radians(-38), 0), hw, 'MetalTrim', segs=6)
    body_obj = cb.build_object(arm_obj, coll)

    # Massive Crystalline Glacial Halberd!
    cw = CharacterBuilder('Frost_Halberd', mats)
    ww = {'Weapon_R': 1.0}
    p0, u_v, r_v, e_v = _weapon_frame(j, 'Weapon_R')
    cw.add_cylinder_part(p0 - u_v * 0.66, p0 + u_v * 1.18, 0.022, 0.026, ww, 'MetalTrim', segs=14, bevel=0.003)
    cw.add_cylinder_part(p0 - u_v * 0.78, p0 - u_v * 0.64, 0.008, 0.028, ww, 'ArmorAccent', segs=8)
    head_c = p0 + u_v * 1.12
    # Top crystal pike spike aligned strictly along halberd shaft axis u_v!
    p_rings = []
    for t, rx, re in [(0.04, 0.018, 0.014), (0.18, 0.048, 0.032), (0.52, 0.004, 0.004)]:
        c = head_c + u_v * t
        p_rings.append([c + r_v * rx, c + e_v * re, c - r_v * rx, c - e_v * re])
    cw.add_loft(p_rings, [ww] * len(p_rings), 'WeaponGlow', cap_start=True, cap_end=True, smooth=False)
    # Huge sculpted crystalline axe blade extending forward (+e_v)
    axe_rings = []
    for t, du, de, th in [
        (0.0,  -0.22, 0.03, 0.016),
        (0.25, -0.28, 0.24, 0.014),
        (0.55,  0.00, 0.38, 0.012),
        (0.85,  0.26, 0.28, 0.010),
        (1.0,   0.18, 0.04, 0.014),
    ]:
        # Build a curved sweeping crystal halberd blade!
        pass
    # Build crisp multi-station axe head along +e_v
    b_rings = []
    for k, (dist_e, h_u, th) in enumerate([(0.02, 0.16, 0.024), (0.14, 0.24, 0.020), (0.28, 0.32, 0.014), (0.38, 0.26, 0.004)]):
        c = head_c + e_v * dist_e
        b_rings.append([
            c + u_v * h_u, c + r_v * th,
            c - u_v * h_u, c - r_v * th,
        ])
    cw.add_loft(b_rings[:3], [ww] * 3, 'WeaponBlade', cap_start=True, cap_end=False, smooth=False)
    cw.add_loft(b_rings[2:], [ww] * 2, 'WeaponGlow', cap_start=False, cap_end=True, smooth=False)
    # Back ice war-pick (-e_v)
    cw.add_cylinder_part(head_c, head_c - e_v * 0.26 + u_v * 0.04, 0.032, 0.005, ww, 'MetalTrim', segs=6)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Frost', style='halberd', w=w)
    _save_and_export('Frost', arm_obj, [body_obj, weapon_obj], manifest)


# ==============================================================================
# 8. VECTOR - Stealth Cyber-Marksman with Recon Helm, Scarf & Long Rail Rifle
# ==============================================================================

def build_vector():
    clear_scene()
    coll = bpy.data.collections.new('Vector')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Vector', {
        'ArmorMain':   dict(color=(0.14, 0.19, 0.21), metallic=0.72, roughness=0.30, coat=0.35, bump=(180, 0.03, 0.04)),
        'ArmorAccent': dict(color=(0.16, 0.78, 0.38), metallic=0.48, roughness=0.24, coat=0.55),
        'MetalTrim':   dict(color=(0.38, 0.44, 0.46), metallic=0.92, roughness=0.24),
        'Undersuit':   dict(color=(0.06, 0.08, 0.09), metallic=0.10, roughness=0.66, bump=(360, 0.06, 0.05)),
        'Cloth':       dict(color=(0.11, 0.18, 0.16), metallic=0.0, roughness=0.82, bump=(420, 0.08, 0.05)),
        'Glow':        dict(color=(0.24, 1.00, 0.48), metallic=0.0, roughness=0.08, emission=(0.24, 1.00, 0.48), emission_strength=5.6, unity_emission_mult=4.0),
        'WeaponBlade': dict(color=(0.16, 0.20, 0.22), metallic=0.92, roughness=0.22),
        'WeaponGlow':  dict(color=(0.28, 1.00, 0.54), metallic=0.0, roughness=0.08, emission=(0.28, 1.00, 0.54), emission_strength=7.0, unity_emission_mult=4.6),
    })

    w, ls = 0.92, 0.90
    j = get_skeleton_joints(width_scale=w, has_scarf=True, has_tassets=False)
    arm_obj = build_armature('Vector', j, coll)

    cb = CharacterBuilder('Vector_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=False, chest_style='standard')
    build_base_arms(cb, j, ls=ls, pauldron_style='sleek')
    build_base_legs(cb, j, ls=ls)
    build_scarf(cb, j, mat='Cloth', stripe_mat='Glow')

    # Stealth Recon Sniper Helmet + Asymmetric Lime Targeting Monocle + Tactical Antenna!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.640))
    cb.add_sphere_part(hc, (0.102, 0.118, 0.120), (0, 0, 0), hw, 'ArmorMain', segs=22, rings=14)
    # Angular stealth ballistic faceplate
    cb.add_beveled_box(hc + Vector((0, -0.095, -0.036)), (0.165, 0.090, 0.110), (math.radians(12), 0, 0), hw, 'Undersuit',
                       bevel=0.012, taper_bot=(0.74, 0.80))
    # Asymmetric glowing lime sniper optics monocle over right eye (-X) + slim visor slit
    cb.add_beveled_box(hc + Vector((0.0, -0.105, 0.016)), (0.175, 0.038, 0.032), (0, 0, 0), hw, 'MetalTrim', bevel=0.005)
    cb.add_beveled_box(hc + Vector((-0.035, -0.122, 0.018)), (0.105, 0.034, 0.048), (0, 0, 0), hw, 'Glow', bevel=0.006)
    # Left-side tactical comms ear pod + tall whip antenna!
    cb.add_beveled_box(hc + Vector((0.108, 0.005, 0.010)), (0.038, 0.072, 0.082), (0, 0, 0), hw, 'ArmorAccent', bevel=0.006)
    cb.add_cylinder_part(hc + Vector((0.118, 0.025, 0.040)), hc + Vector((0.128, 0.065, 0.255)),
                         0.010, 0.004, hw, 'MetalTrim', segs=10)
    cb.add_sphere_part(hc + Vector((0.128, 0.065, 0.258)), 0.011, (0, 0, 0), hw, 'Glow', segs=8, rings=6)
    body_obj = cb.build_object(arm_obj, coll)

    # Long-Barrel Cyber Sniper Rail Rifle!
    cw = CharacterBuilder('Vector_RailRifle', mats)
    ww = {'Weapon_R': 1.0}
    p0, u_v, r_v, e_v = _weapon_frame(j, 'Weapon_R')
    # Stock & Pistol Grip & Receiver
    cw.add_cylinder_part(p0 - u_v * 0.34, p0 + u_v * 0.32, 0.038, 0.048, ww, 'ArmorMain', segs=12, bevel=0.005)
    cw.add_cylinder_part(p0 - u_v * 0.36 - e_v * 0.02, p0 - u_v * 0.16 - e_v * 0.02, 0.056, 0.044, ww, 'Undersuit', segs=10, bevel=0.004)
    # Twin parallel magnetic accelerator rails (upper + lower) with glowing lime plasma core between!
    cw.add_cylinder_part(p0 + u_v * 0.26 + e_v * 0.044, p0 + u_v * 1.24 + e_v * 0.044, 0.022, 0.018, ww, 'WeaponBlade', segs=10, bevel=0.002)
    cw.add_cylinder_part(p0 + u_v * 0.26 - e_v * 0.036, p0 + u_v * 1.24 - e_v * 0.036, 0.022, 0.018, ww, 'WeaponBlade', segs=10, bevel=0.002)
    cw.add_cylinder_part(p0 + u_v * 0.24 + e_v * 0.004, p0 + u_v * 1.28 + e_v * 0.004, 0.016, 0.014, ww, 'WeaponGlow', segs=12, bevel=0.001)
    # Barrel rail clamps
    for d in (0.48, 0.80, 1.12):
        cw.add_cylinder_part(p0 + u_v * d + e_v * 0.004, p0 + u_v * (d + 0.045) + e_v * 0.004,
                             0.058, 0.058, ww, 'ArmorAccent', segs=8, bevel=0.003)
    # Top sniper scope with glowing green objective lens!
    cw.add_cylinder_part(p0 + u_v * 0.04 + e_v * 0.095, p0 + u_v * 0.36 + e_v * 0.095, 0.028, 0.034, ww, 'MetalTrim', segs=14, bevel=0.003)
    cw.add_cylinder_part(p0 + u_v * 0.34 + e_v * 0.095, p0 + u_v * 0.38 + e_v * 0.095, 0.028, 0.026, ww, 'Glow', segs=14)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Vector', style='rifle', w=w)
    _save_and_export('Vector', arm_obj, [body_obj, weapon_obj], manifest)


# ==============================================================================
# 9. CHRONOS - Time Weaver with Gold Mask, Spinning Clock Halo, Orbs & Twin Blades
# ==============================================================================

def build_chronos():
    clear_scene()
    coll = bpy.data.collections.new('Chronos')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Chronos', {
        'ArmorMain':   dict(color=(0.11, 0.09, 0.27), metallic=0.68, roughness=0.26, coat=0.55, bump=(160, 0.03, 0.03)),
        'ArmorAccent': dict(color=(0.96, 0.76, 0.22), metallic=0.95, roughness=0.18, coat=0.35),
        'MetalTrim':   dict(color=(0.86, 0.74, 0.42), metallic=0.95, roughness=0.20),
        'Undersuit':   dict(color=(0.06, 0.05, 0.14), metallic=0.12, roughness=0.64),
        'Cloth':       dict(color=(0.16, 0.12, 0.34), metallic=0.0, roughness=0.80, sheen=0.18),
        'Glow':        dict(color=(0.45, 0.94, 1.00), metallic=0.0, roughness=0.08, emission=(0.45, 0.94, 1.00), emission_strength=5.6, unity_emission_mult=4.0),
        'WeaponBlade': dict(color=(0.96, 0.76, 0.22), metallic=0.96, roughness=0.16),
        'WeaponGlow':  dict(color=(0.50, 0.96, 1.00), metallic=0.0, roughness=0.06, emission=(0.50, 0.96, 1.00), emission_strength=7.0, unity_emission_mult=4.6),
    })

    w, ls = 0.94, 0.92
    j = get_skeleton_joints(width_scale=w, has_ribbons=True, has_halo=True, halo_back=True, has_orbs=True, has_weapon_l=True, has_tassets=True)
    arm_obj = build_armature('Chronos', j, coll)

    cb = CharacterBuilder('Chronos_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=False, cloth_skirt=True, chest_style='diamond')
    build_base_arms(cb, j, ls=ls, pauldron_style='winged')
    build_base_legs(cb, j, ls=ls)
    build_ribbons(cb, j, mat_l='ArmorAccent', mat_r='Glow')
    build_orbs(cb, j, radius=0.065, style='clockwork')

    # Regal Clockwork Sentinel Golden Mask + Spinning Golden Clock Halo behind Head!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.640))
    cb.add_sphere_part(hc, (0.100, 0.112, 0.118), (0, 0, 0), hw, 'ArmorMain', segs=22, rings=14)
    # Sculpted ornate golden faceplate mask
    cb.add_beveled_box(hc + Vector((0, -0.102, 0.0)), (0.165, 0.048, 0.185), (math.radians(4), 0, 0), hw, 'ArmorAccent',
                       bevel=0.014, taper_top=(0.95, 0.9), taper_bot=(0.68, 0.85))
    cb.add_beveled_box(hc + Vector((0, -0.128, 0.018)), (0.145, 0.018, 0.028), (0, 0, 0), hw, 'Glow', bevel=0.004)
    cb.add_crystal_part(hc + Vector((0, -0.118, 0.092)), (0.022, 0.014, 0.056), (0, 0, 0), hw, 'Glow', segs=4)
    # Spinning Golden Clockwork Halo Ring behind head (bound to Halo bone!)
    h_pos = j['Halo']
    cb.add_torus_ring(h_pos, 0.245, 0.016, (math.radians(90), 0, 0), {'Halo': 1.0}, 'ArmorAccent', major_segs=32, minor_segs=8)
    cb.add_torus_ring(h_pos, 0.180, 0.010, (math.radians(90), 0, 0), {'Halo': 1.0}, 'Glow', major_segs=28, minor_segs=8)
    # 12 golden clock-dial Roman ticks around the halo!
    for k in range(12):
        a = k * (2.0 * math.pi / 12.0)
        p_in = h_pos + Vector((math.cos(a) * 0.18, 0, math.sin(a) * 0.18))
        p_out = h_pos + Vector((math.cos(a) * 0.285, 0, math.sin(a) * 0.285))
        cb.add_cylinder_part(p_in, p_out, 0.010, 0.006, {'Halo': 1.0}, 'ArmorAccent', segs=6)
    body_obj = cb.build_object(arm_obj, coll)

    # Twin Golden Clockwork Chrono-Blades (Right + Left hand!)
    cw = CharacterBuilder('Chronos_Blades', mats)
    for wb, scale_len in [('Weapon_R', 1.0), ('Weapon_L', 0.90)]:
        ww = {wb: 1.0}
        p0, u_v, r_v, e_v = _weapon_frame(j, wb)
        cw.add_cylinder_part(p0 - u_v * 0.14, p0 + u_v * 0.10, 0.016, 0.018, ww, 'Undersuit', segs=12)
        # Golden clockwork gear-disc handguard aligned strictly along blade axis u_v!
        cw.add_cylinder_part(p0 + u_v * 0.105, p0 + u_v * 0.135, 0.082, 0.082, ww, 'WeaponBlade', segs=16, bevel=0.004)
        cw.add_cylinder_part(p0 + u_v * 0.108, p0 + u_v * 0.132, 0.056, 0.056, ww, 'Glow', segs=12, bevel=0.002)
        # Sleek twin-edged golden + time-cyan energy blade (clock-hand silhouette!)
        blen = 0.78 * scale_len
        b_rings = []
        for t, we, wr in [(0.0, 0.036, 0.010), (0.25, 0.052, 0.012), (0.72, 0.038, 0.009), (1.0, 0.004, 0.003)]:
            c = p0 + u_v * (0.14 + t * blen)
            b_rings.append([c + e_v * we, c + r_v * wr, c - e_v * we, c - r_v * wr])
        cw.add_loft(b_rings, [ww] * len(b_rings), 'WeaponGlow' if wb == 'Weapon_R' else 'WeaponBlade', cap_start=True, cap_end=True, smooth=False)
        # Inner contrasting blade spine
        cw.add_cylinder_part(p0 + u_v * 0.14, p0 + u_v * (0.14 + blen * 0.85), 0.014, 0.005, ww,
                             'WeaponBlade' if wb == 'Weapon_R' else 'WeaponGlow', segs=8)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Chronos', style='dual_blades', w=w)
    _save_and_export('Chronos', arm_obj, [body_obj, weapon_obj], manifest)


# ==============================================================================
# 10. BERSERK - Cyber Berserker with Horned Minotaur Helm, Spikes & Twin War-Axes
# ==============================================================================

def build_berserk():
    clear_scene()
    coll = bpy.data.collections.new('Berserk')
    bpy.context.scene.collection.children.link(coll)

    mats, manifest = create_materials('Berserk', {
        'ArmorMain':   dict(color=(0.12, 0.10, 0.14), metallic=0.80, roughness=0.30, coat=0.35, bump=(160, 0.05, 0.05)),
        'ArmorAccent': dict(color=(0.94, 0.10, 0.18), metallic=0.48, roughness=0.22, coat=0.70),
        'MetalTrim':   dict(color=(0.44, 0.42, 0.46), metallic=0.94, roughness=0.24),
        'Undersuit':   dict(color=(0.06, 0.05, 0.07), metallic=0.10, roughness=0.70),
        'Cloth':       dict(color=(0.30, 0.05, 0.08), metallic=0.0, roughness=0.84),
        'Glow':        dict(color=(1.00, 0.34, 0.10), metallic=0.0, roughness=0.08, emission=(1.00, 0.34, 0.10), emission_strength=6.0, unity_emission_mult=4.2),
        'WeaponBlade': dict(color=(0.24, 0.22, 0.26), metallic=0.94, roughness=0.18),
        'WeaponGlow':  dict(color=(1.00, 0.22, 0.10), metallic=0.0, roughness=0.08, emission=(1.00, 0.22, 0.10), emission_strength=7.2, unity_emission_mult=4.6),
    })

    w, ls = 1.12, 1.12
    j = get_skeleton_joints(width_scale=w, has_weapon_l=True, has_tassets=True)
    arm_obj = build_armature('Berserk', j, coll)

    cb = CharacterBuilder('Berserk_Body', mats)
    build_base_torso(cb, j, w=w, heavy_armor=True, chest_style='standard')
    build_base_arms(cb, j, ls=ls, pauldron_style='spiked', gauntlet_style='heavy')
    build_base_legs(cb, j, ls=ls, heavy_boots=True)

    # Fierce Horned Cyber-Minotaur Helm with Burning Ember Visor & Huge Curved Bull Horns!
    hw = {'Head': 1.0}
    hc = Vector((0.0, -0.004, 1.642))
    cb.add_beveled_box(hc, (0.22, 0.25, 0.24), (0, 0, 0), hw, 'ArmorMain', bevel=0.022, taper_top=(0.92, 0.90), taper_bot=(0.82, 0.86))
    # Fierce burning red-orange angry V-visor
    cb.add_beveled_box(hc + Vector((0, -0.122, 0.014)), (0.195, 0.036, 0.048), (0, 0, 0), hw, 'Glow', bevel=0.006)
    # Armored bull jaw grille
    cb.add_beveled_box(hc + Vector((0, -0.112, -0.068)), (0.19, 0.10, 0.095), (math.radians(14), 0, 0), hw, 'MetalTrim', bevel=0.010, taper_bot=(0.78, 0.85))
    # Huge sweeping curved Minotaur horns curving outward then sharply forward-up!
    for sign in (-1, 1):
        h_rings = []
        for k in range(12):
            t = k / 11.0
            hx = 0.095 + 0.195 * math.sin(t * math.pi * 0.65)
            hy = -0.01 - 0.14 * (t ** 1.35)
            hz = 0.06 + 0.22 * (t ** 1.45)
            rad = 0.036 * (1.0 - 0.88 * t)
            c = hc + Vector((sign * hx, hy, hz))
            pts = ellipse_ring(rad, rad, segs=10)
            h_rings.append([c + Vector((px, py * 0.5, py)) for (px, py) in pts])
        cb.add_loft(h_rings, [hw] * len(h_rings), 'ArmorAccent', cap_start=True, cap_end=True, smooth=True)
    body_obj = cb.build_object(arm_obj, coll)

    # Brutal Twin Plasma War-Axes (Right + Left hand!)
    cw = CharacterBuilder('Berserk_TwinAxes', mats)
    for wb, scale in [('Weapon_R', 1.0), ('Weapon_L', 0.94)]:
        ww = {wb: 1.0}
        p0, u_v, r_v, e_v = _weapon_frame(j, wb)
        cw.add_cylinder_part(p0 - u_v * 0.24, p0 + u_v * (0.68 * scale), 0.022, 0.026, ww, 'MetalTrim', segs=12, bevel=0.003)
        cw.add_cylinder_part(p0 - u_v * 0.28, p0 - u_v * 0.22, 0.036, 0.030, ww, 'ArmorAccent', segs=10)
        head_c = p0 + u_v * (0.56 * scale)
        # Double-beveled brutal war-axe head with glowing molten cutting edge!
        a_rings = []
        for dist_e, h_u, th in [(0.02, 0.11 * scale, 0.024), (0.14 * scale, 0.18 * scale, 0.018), (0.25 * scale, 0.24 * scale, 0.012), (0.33 * scale, 0.26 * scale, 0.004)]:
            c = head_c + e_v * dist_e
            a_rings.append([c + u_v * h_u, c + r_v * th, c - u_v * h_u, c - r_v * th])
        cw.add_loft(a_rings[:3], [ww] * 3, 'WeaponBlade', cap_start=True, cap_end=False, smooth=False)
        cw.add_loft(a_rings[2:], [ww] * 2, 'WeaponGlow', cap_start=False, cap_end=True, smooth=False)
        # Back spike on axe head
        cw.add_cylinder_part(head_c, head_c - e_v * (0.18 * scale), 0.034, 0.005, ww, 'ArmorAccent', segs=6)
    weapon_obj = cw.build_object(arm_obj, coll)

    build_all_animations(arm_obj, 'Berserk', style='dual_axes', w=w)
    _save_and_export('Berserk', arm_obj, [body_obj, weapon_obj], manifest)


def main():
    t0 = time.time()
    for fn in (build_pyro, build_frost, build_vector, build_chronos, build_berserk):
        fn()
    print(f"[Batch 2] Built & exported all 5 fighters in {time.time() - t0:.1f}s!")


if __name__ == '__main__':
    main()
