"""
build_titan_hq.py - Builds the high-detail concept-art Titan (matching titan_realistic_character.jpg
& titan_realistic_hammer.jpg) + 14 skeletal combat animations, saves titan_hq.blend, and renders
Cycles GPU studio preview sheets for user review.

NOTE: Does NOT export FBX into Unity Assets/ until explicitly approved by the user!
"""
import math
import os
import sys
import bpy
import numpy as np
from mathutils import Vector, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_DIR = os.path.normpath(os.path.join(SCRIPT_DIR, '..', 'common'))
for d in (SCRIPT_DIR, COMMON_DIR):
    if d not in sys.path:
        sys.path.insert(0, d)

import titan_hq_materials
import titan_hq_mesh
import bake_titan_hq_textures
import fighter_anim


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def setup_cycles_gpu(samples=56):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = samples
    sc.cycles.use_adaptive_sampling = True
    sc.cycles.adaptive_threshold = 0.015
    sc.cycles.use_denoising = True
    sc.cycles.max_bounces = 8
    sc.cycles.diffuse_bounces = 3
    sc.cycles.glossy_bounces = 4
    sc.cycles.transmission_bounces = 4

    prefs = bpy.context.preferences.addons['cycles'].preferences
    selected = False
    for dev_type in ('OPTIX', 'CUDA'):
        try:
            prefs.compute_device_type = dev_type
            prefs.refresh_devices()
            gpus = [d for d in prefs.devices if d.type == dev_type]
            if gpus:
                for d in prefs.devices:
                    d.use = (d.type == dev_type)
                sc.cycles.device = 'GPU'
                selected = True
                print(f"[TitanHQ] Cycles GPU active ({dev_type}: {gpus[0].name})")
                break
        except Exception as e:
            print(f"[TitanHQ] GPU probe {dev_type} skipped: {e}")
    if not selected:
        sc.cycles.device = 'CPU'
        print("[TitanHQ] Fallback to Cycles CPU")

    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'AgX'
    try:
        sc.view_settings.look = 'AgX - Medium High Contrast'
    except Exception:
        pass
    sc.view_settings.exposure = 0.08


def setup_studio_scene():
    """Creates a clean neutral-dark concept-art studio with softbox key, cool fill, warm-amber & steel rims."""
    sc = bpy.context.scene
    coll = bpy.data.collections.new('_Studio')
    sc.collection.children.link(coll)

    # Subtle neutral studio world so chrome pistons & visor glass get crisp reflections
    world = bpy.data.worlds.new('TitanStudioWorld')
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputWorld')
    bg = nt.nodes.new('ShaderNodeBackground')
    bg.inputs['Color'].default_value = (0.11, 0.125, 0.150, 1.0)
    bg.inputs['Strength'].default_value = 0.90
    nt.links.new(bg.outputs['Background'], out.inputs['Surface'])
    sc.world = world

    # Smooth neutral-slate studio floor disc at Z = 0
    bpy.ops.mesh.primitive_cylinder_add(vertices=72, radius=8.0, depth=0.04, location=(0, 0, -0.02))
    floor = bpy.context.active_object
    floor.name = 'Studio_Floor'
    for c in list(floor.users_collection):
        c.objects.unlink(floor)
    coll.objects.link(floor)

    fmat = bpy.data.materials.new('Studio_Floor_Mat')
    fmat.use_nodes = True
    bsdf = fmat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value = (0.11, 0.12, 0.14, 1.0)
    bsdf.inputs['Metallic'].default_value = 0.08
    bsdf.inputs['Roughness'].default_value = 0.45
    floor.data.materials.append(fmat)

    def add_area_light(name, loc, target, energy, size, color):
        ldata = bpy.data.lights.new(name, type='AREA')
        ldata.energy = energy
        ldata.size = size
        ldata.color = color
        lobj = bpy.data.objects.new(name, ldata)
        lobj.location = Vector(loc)
        direction = Vector(target) - Vector(loc)
        lobj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
        coll.objects.link(lobj)
        return lobj

    # Balanced concept-art studio 5-point rig (highlights gunmetal bevels, orange plates, chrome pistons)
    add_area_light('Key_Main',    (-2.6, -3.2, 2.9), (0, 0, 1.15), 420.0, 2.4, (1.00, 0.97, 0.93))
    add_area_light('Fill_Cool',   (3.0, -2.2, 1.9),  (0, 0, 1.05), 185.0, 2.8, (0.80, 0.89, 1.00))
    add_area_light('Rim_Amber',   (2.1, 2.7, 2.3),   (0, 0, 1.20), 320.0, 1.9, (1.00, 0.72, 0.46))
    add_area_light('Rim_Steel',   (-2.2, 2.4, 1.9),  (0, 0, 1.15), 260.0, 1.8, (0.72, 0.86, 1.00))
    add_area_light('Top_Softbox', (0.0, -0.4, 4.1),  (0, 0, 1.10), 170.0, 2.6, (0.98, 0.98, 1.00))

    cdata = bpy.data.cameras.new('Studio_Cam')
    cdata.lens = 58.0
    cobj = bpy.data.objects.new('Studio_Cam', cdata)
    coll.objects.link(cobj)
    sc.camera = cobj
    return cobj, floor


def aim_camera(cam, loc, target, lens=58.0):
    cam.data.lens = lens
    cam.location = Vector(loc)
    direction = Vector(target) - Vector(loc)
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()


def render_to_array(cam, loc, target, width, height, tmp_path, lens=58.0):
    sc = bpy.context.scene
    sc.render.resolution_x = width
    sc.render.resolution_y = height
    sc.render.resolution_percentage = 100
    sc.render.filepath = tmp_path
    aim_camera(cam, loc, target, lens=lens)
    bpy.ops.render.render(write_still=True)

    img = bpy.data.images.load(tmp_path, check_existing=False)
    arr = np.array(img.pixels[:], dtype=np.float32).reshape((height, width, 4))
    bpy.data.images.remove(img)
    return arr


def save_rgba_array(arr, out_path):
    h, w, _ = arr.shape
    img = bpy.data.images.new('_CompositeOut', width=w, height=h, alpha=True)
    img.pixels.foreach_set(arr.ravel())
    img.filepath_raw = out_path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)
    print(f"[TitanHQ] Saved preview: {out_path} ({w}x{h})")


def compose_grid(tiles, rows, cols, border=10, bg_col=(0.045, 0.052, 0.064, 1.0)):
    th, tw, _ = tiles[0].shape
    out_w = cols * tw + (cols + 1) * border
    out_h = rows * th + (rows + 1) * border
    canvas = np.zeros((out_h, out_w, 4), dtype=np.float32)
    canvas[:, :, :] = bg_col
    for idx, tile in enumerate(tiles):
        r = idx // cols
        c = idx % cols
        y0 = out_h - (r + 1) * (th + border)
        x0 = border + c * (tw + border)
        canvas[y0:y0 + th, x0:x0 + tw, :] = tile
    return canvas


def set_rest_pose(arm_obj):
    arm_obj.data.pose_position = 'REST'
    bpy.context.view_layer.update()


def set_action_frame(arm_obj, actions, name, frame):
    arm_obj.data.pose_position = 'POSE'
    arm_obj.animation_data.action = actions[name]
    bpy.context.scene.frame_set(frame)
    bpy.context.view_layer.update()


def main():
    clear_scene()

    char_coll = bpy.data.collections.new('TitanHQ')
    bpy.context.scene.collection.children.link(char_coll)

    mats = titan_hq_materials.create_materials()
    arm_obj, body_obj, hammer_obj, joints = titan_hq_mesh.build_titan_hq(mats, char_coll)

    # Print polycount diagnostics
    body_verts = len(body_obj.data.vertices)
    body_polys = len(body_obj.data.polygons)
    ham_verts = len(hammer_obj.data.vertices)
    ham_polys = len(hammer_obj.data.polygons)
    print(f"[TitanHQ] Body mesh: {body_verts} verts, {body_polys} polys")
    print(f"[TitanHQ] Hammer mesh: {ham_verts} verts, {ham_polys} polys")
    print(f"[TitanHQ] Total: {body_verts + ham_verts} verts, {body_polys + ham_polys} polys")

    # Build all 14 skeletal combat animations (hammer style)
    actions = fighter_anim.build_all_animations(arm_obj, 'Titan', style='hammer', w=1.18)
    print(f"[TitanHQ] Built {len(actions)} animations: {sorted(actions.keys())}")

    # Bake real 2048x2048 PBR Texture Maps (Albedo+AO, Metallic, Roughness, Normal, Emission)
    # for both Body and Hydraulic Jet Hammer, replace multi-slot shaders with single crisp PBR
    # Image-Texture materials, and pack into titan_hq.blend so EEVEE Material Preview, Cycles & Unity pop!
    tex_dir = os.path.join(SCRIPT_DIR, 'textures')
    bake_titan_hq_textures.bake_all_titan_hq_textures(arm_obj, body_obj, hammer_obj, tex_dir, res=2048)

    # Save .blend file (for live inspection in Blender / future approval export)
    blend_path = os.path.join(SCRIPT_DIR, 'titan_hq.blend')
    set_action_frame(arm_obj, actions, 'Titan_Idle', 1)
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[TitanHQ] Saved textured blend: {blend_path}")

    # Setup Cycles GPU studio & render preview sheets
    out_dir = os.path.join(SCRIPT_DIR, 'preview')
    os.makedirs(out_dir, exist_ok=True)
    tmp_path = os.path.join(out_dir, '_tmp_tile.png')

    setup_cycles_gpu(samples=52)
    cam, floor = setup_studio_scene()

    # ------------------------------------------------------------------
    # 1. Turnaround Sheet (4 panels: Rest Front, Hero 3/4 Idle, Side, Back 3/4)
    # ------------------------------------------------------------------
    tw, th = 640, 960
    turn_tiles = []

    # Panel 1: Rest Front A-Pose (hide held hammer briefly? Keep hammer in Idle/Poses, show clean armor A-pose in Panel 1!)
    set_rest_pose(arm_obj)
    hammer_obj.hide_render = True
    turn_tiles.append(render_to_array(cam, (0.0, -3.95, 1.02), (0.0, 0.0, 0.96), tw, th, tmp_path, lens=55))
    hammer_obj.hide_render = False

    # Panel 2: Hero 3/4 Front Combat Idle with Hydraulic Jet Hammer!
    set_action_frame(arm_obj, actions, 'Titan_Idle', 1)
    turn_tiles.append(render_to_array(cam, (-2.25, -3.55, 1.24), (0.0, -0.05, 1.08), tw, th, tmp_path, lens=52))

    # Panel 3: Side Profile (clean Rest A-pose showing full armored silhouette & boots at Z=0!)
    set_rest_pose(arm_obj)
    hammer_obj.hide_render = True
    turn_tiles.append(render_to_array(cam, (-3.85, -0.35, 1.02), (0.0, 0.0, 0.96), tw, th, tmp_path, lens=55))

    # Panel 4: Back 3/4 View (clean Rest A-pose showing dorsal thruster pack, rear scapula/glute/hamstring armor!)
    turn_tiles.append(render_to_array(cam, (1.55, 3.65, 1.16), (0.0, 0.05, 0.96), tw, th, tmp_path, lens=55))
    hammer_obj.hide_render = False

    turn_img = compose_grid(turn_tiles, rows=1, cols=4, border=10)
    save_rgba_array(turn_img, os.path.join(out_dir, 'titan_hq_turnaround.png'))

    # ------------------------------------------------------------------
    # 2. High-Res Detail Close-Ups (1x3: Helmet+Torso | Arm+5-Finger Glove | Standalone Jet Hammer!)
    # ------------------------------------------------------------------
    cw, ch = 800, 800
    close_tiles = []

    # Panel 1: Helmet, Visor, Amber Chevron, Cuirass, Shoulder Harness & Chrome Torso Pistons
    set_rest_pose(arm_obj)
    hammer_obj.hide_render = True
    close_tiles.append(render_to_array(cam, (-0.52, -1.68, 1.54), (0.0, -0.04, 1.46), cw, ch, tmp_path, lens=65))

    # Panel 2: Left Arm, Multi-Plane Pauldron, Braided Forearm Hose & 5-Finger Armored Tactical Glove
    hand_l = joints['Hand.L']
    fore_l = joints['LowerArm.L']
    arm_tgt = hand_l.lerp(fore_l, 0.25)
    close_tiles.append(render_to_array(cam, (arm_tgt.x + 0.45, -1.02, arm_tgt.z + 0.14), arm_tgt, cw, ch, tmp_path, lens=65))
    hammer_obj.hide_render = False

    # Panel 3: Dedicated Standalone Exposed 4-Piston Hydraulic Jet Hammer (using the baked 2K PBR Hammer!)
    body_obj.hide_render = True
    hammer_obj.hide_render = True
    floor.hide_render = True

    ham_coll = bpy.data.collections.new('_HammerPreview')
    bpy.context.scene.collection.children.link(ham_coll)
    solo_ham = hammer_obj.copy()
    solo_ham.data = hammer_obj.data.copy()
    solo_ham.hide_render = False
    solo_ham.parent = None
    solo_ham.modifiers.clear()
    ham_coll.objects.link(solo_ham)
    # Tilt diagonally at dramatic studio angle showing BOTH weathered orange face + 4 chrome pistons + heat-blued nozzle!
    solo_ham.location = Vector((0.0, 0.0, 0.0))
    solo_ham.rotation_euler = Euler((math.radians(42), math.radians(-22), math.radians(-42)), 'XYZ')
    bpy.context.view_layer.update()

    # Auto-frame camera directly on standalone hammer's actual world bounding-box center!
    bb_world = [solo_ham.matrix_world @ Vector(corner) for corner in solo_ham.bound_box]
    bb_center = sum(bb_world, Vector((0, 0, 0))) / 8.0
    cam_tgt = bb_center + Vector((0.0, 0.0, 0.06))
    close_tiles.append(render_to_array(cam, cam_tgt + Vector((-1.45, -1.95, 0.42)), cam_tgt, cw, ch, tmp_path, lens=54))

    # Remove temporary standalone hammer & restore character + floor
    bpy.data.objects.remove(solo_ham, do_unlink=True)
    bpy.data.collections.remove(ham_coll)
    body_obj.hide_render = False
    hammer_obj.hide_render = False
    floor.hide_render = False

    close_img = compose_grid(close_tiles, rows=1, cols=3, border=10)
    save_rgba_array(close_img, os.path.join(out_dir, 'titan_hq_closeups.png'))

    # ------------------------------------------------------------------
    # 3. Combat Animation Showcase (1x4: Idle | Run | Overhead Smash Jab3 | Victory)
    # ------------------------------------------------------------------
    pw, ph = 640, 680
    pose_shots = [
        ('Titan_Idle',    1,  (-2.85, -2.15, 1.18), (0.0, -0.05, 1.05)),
        ('Titan_Run',     5,  (-3.15, -1.75, 1.18), (0.0, -0.05, 1.02)),
        ('Titan_Jab3',    12, (-4.10, -2.35, 1.48), (0.0, -0.15, 1.28)),
        ('Titan_Victory', 1,  (-2.25, -2.95, 1.25), (0.0,  0.00, 1.10)),
    ]
    pose_tiles = []
    for act_name, frame, cloc, ctgt in pose_shots:
        set_action_frame(arm_obj, actions, act_name, frame)
        pose_tiles.append(render_to_array(cam, cloc, ctgt, pw, ph, tmp_path, lens=52))

    pose_img = compose_grid(pose_tiles, rows=1, cols=4, border=10)
    save_rgba_array(pose_img, os.path.join(out_dir, 'titan_hq_poses.png'))

    # Cleanup temp tile
    if os.path.exists(tmp_path):
        try:
            os.remove(tmp_path)
        except OSError:
            pass

    print("[TitanHQ] ALL PREVIEWS COMPLETE! (Not exported to Unity Assets/ - awaiting user approval)")


if __name__ == '__main__':
    main()
