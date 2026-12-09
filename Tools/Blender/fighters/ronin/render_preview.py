"""
render_preview.py - High-craft Cycles OPTIX GPU studio renderer for Ronin review sheets.
Produces:
  1. ronin_turnaround.png   (4-angle turnaround: Rest Front, Hero 3/4 Idle, Side, Back)
  2. ronin_closeup.png      (Detailed upper-body, Kabuto helmet, visor & katana close-up)
  3. ronin_animations.png   (2x4 grid of real skeletal animation poses from 2.5D fighter angle)
  4. ronin_motion_strip.png (2x4 sequential keyframe motion strips: Run cycle + IaiDash/Jab1 arc)
"""
import math
import os
import bpy
import numpy as np
from mathutils import Vector


def _setup_cycles_gpu(samples=48):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = samples
    sc.cycles.use_adaptive_sampling = True
    sc.cycles.adaptive_threshold = 0.02
    sc.cycles.use_denoising = True
    sc.cycles.max_bounces = 6
    sc.cycles.diffuse_bounces = 2
    sc.cycles.glossy_bounces = 3

    # Prefer OPTIX -> CUDA -> CPU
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
                print(f"[Render] Using Cycles GPU ({dev_type}: {gpus[0].name})")
                break
        except Exception:
            pass
    if not selected:
        sc.cycles.device = 'CPU'
        print("[Render] Fallback to Cycles CPU")

    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'AgX'
    try:
        sc.view_settings.look = 'AgX - Medium High Contrast'
    except Exception:
        pass
    sc.view_settings.exposure = 0.15


def _setup_studio_scene():
    """Creates a clean dark-slate fighting-game studio backdrop, floor disc, and 3-point lights."""
    sc = bpy.context.scene
    coll = bpy.data.collections.get('_Studio')
    if coll is None:
        coll = bpy.data.collections.new('_Studio')
        sc.collection.children.link(coll)

    # Dark moody gradient world so dark armor catches rim light & cyan plasma pops!
    world = bpy.data.worlds.new('RoninStudioWorld')
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputWorld')
    bg = nt.nodes.new('ShaderNodeBackground')
    bg.inputs['Color'].default_value = (0.045, 0.055, 0.080, 1.0)
    bg.inputs['Strength'].default_value = 0.85
    nt.links.new(bg.outputs['Background'], out.inputs['Surface'])
    sc.world = world

    # Subtle reflective matte studio floor plane at Z = 0.0
    bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=6.5, depth=0.04, location=(0, 0, -0.02))
    floor = bpy.context.active_object
    floor.name = 'Studio_Floor'
    for c in list(floor.users_collection):
        c.objects.unlink(floor)
    coll.objects.link(floor)

    fmat = bpy.data.materials.new('Studio_Floor_Mat')
    fmat.use_nodes = True
    bsdf = fmat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value = (0.055, 0.065, 0.090, 1.0)
    bsdf.inputs['Metallic'].default_value = 0.15
    bsdf.inputs['Roughness'].default_value = 0.42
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

    # 3-Point + Top Hero Studio Lighting
    add_area_light('Key_Light',   (-2.4, -3.0, 2.8), (0, 0, 1.05), 320.0, 2.2, (1.00, 0.96, 0.92))
    add_area_light('Fill_Light',  (2.8, -2.0, 1.8),  (0, 0, 1.00), 130.0, 2.6, (0.76, 0.88, 1.00))
    add_area_light('Rim_Cyan',    (1.8, 2.6, 2.3),   (0, 0, 1.15), 280.0, 1.8, (0.45, 0.88, 1.00))
    add_area_light('Rim_Crimson', (-2.1, 2.2, 1.7),  (0, 0, 1.00), 190.0, 1.6, (1.00, 0.48, 0.48))
    add_area_light('Top_Kicker',  (0.0, -0.5, 3.8),  (0, 0, 1.00), 110.0, 2.0, (0.95, 0.97, 1.00))

    # Camera
    cdata = bpy.data.cameras.new('Studio_Cam')
    cdata.lens = 58.0
    cobj = bpy.data.objects.new('Studio_Cam', cdata)
    coll.objects.link(cobj)
    sc.camera = cobj
    return cobj


def _aim_camera(cam, loc, target, lens=58.0):
    cam.data.lens = lens
    cam.location = Vector(loc)
    direction = Vector(target) - Vector(loc)
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()


def _render_to_array(cam, loc, target, width, height, tmp_path, lens=58.0):
    sc = bpy.context.scene
    sc.render.resolution_x = width
    sc.render.resolution_y = height
    sc.render.resolution_percentage = 100
    sc.render.filepath = tmp_path
    _aim_camera(cam, loc, target, lens=lens)
    bpy.ops.render.render(write_still=True)

    img = bpy.data.images.load(tmp_path, check_existing=False)
    arr = np.array(img.pixels[:], dtype=np.float32).reshape((height, width, 4))
    bpy.data.images.remove(img)
    return arr  # bottom-up RGBA float [0..1]


def _save_rgba_array(arr, out_path):
    """Saves bottom-up RGBA float32 numpy array (H, W, 4) to PNG via Blender image API."""
    h, w, _ = arr.shape
    img = bpy.data.images.new('_CompositeOut', width=w, height=h, alpha=True)
    img.pixels.foreach_set(arr.ravel())
    img.filepath_raw = out_path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)
    print(f"[Render] Saved: {out_path} ({w}x{h})")


def _compose_grid(tiles, rows, cols, border=8, bg_col=(0.025, 0.030, 0.042, 1.0)):
    """tiles: list of (H, W, 4) bottom-up arrays in row-major top-to-bottom order."""
    th, tw, _ = tiles[0].shape
    out_w = cols * tw + (cols + 1) * border
    out_h = rows * th + (rows + 1) * border
    canvas = np.zeros((out_h, out_w, 4), dtype=np.float32)
    canvas[:, :, :] = bg_col

    for idx, tile in enumerate(tiles):
        r = idx // cols  # 0 = top row
        c = idx % cols
        # bottom-up Y placement
        y0 = out_h - (r + 1) * (th + border)
        x0 = border + c * (tw + border)
        canvas[y0:y0 + th, x0:x0 + tw, :] = tile
    return canvas


def _set_rest_pose(arm_obj):
    arm_obj.animation_data.action = None
    for pb in arm_obj.pose.bones:
        pb.location = Vector((0, 0, 0))
        pb.rotation_euler = (0, 0, 0)
        pb.scale = Vector((1, 1, 1))
    bpy.context.view_layer.update()


def _set_action_frame(arm_obj, actions, name, frame):
    arm_obj.animation_data.action = actions[name]
    bpy.context.scene.frame_set(frame)
    bpy.context.view_layer.update()


def render_all_previews(arm_obj, actions, out_dir, samples=44):
    os.makedirs(out_dir, exist_ok=True)
    tmp_path = os.path.join(out_dir, '_tmp_tile.png')

    _setup_cycles_gpu(samples=samples)
    cam = _setup_studio_scene()

    # ------------------------------------------------------------------
    # 1. Turnaround Sheet (4 panels: Rest Front, Idle Hero 3/4, Rest Side, Rest Back)
    # ------------------------------------------------------------------
    tw, th = 600, 900
    turn_tiles = []

    # Panel 1: Rest A-Pose Front (shows symmetry, proportions, silhouette, katana & scabbard)
    _set_rest_pose(arm_obj)
    turn_tiles.append(_render_to_array(cam, (0.0, -3.65, 1.06), (0.0, 0.0, 0.98), tw, th, tmp_path, lens=55))

    # Panel 2: Hero 3/4 Idle Guard Stance
    _set_action_frame(arm_obj, actions, 'Ronin_Idle', 1)
    turn_tiles.append(_render_to_array(cam, (-1.95, -2.95, 1.12), (0.0, -0.05, 0.92), tw, th, tmp_path, lens=55))

    # Panel 3: Side Profile (Idle Stance from right/fighting camera view)
    _set_action_frame(arm_obj, actions, 'Ronin_Idle', 1)
    turn_tiles.append(_render_to_array(cam, (-3.55, -0.35, 1.02), (0.0, 0.0, 0.92), tw, th, tmp_path, lens=55))

    # Panel 4: Back 3/4 View (Rest pose showing Shikoro helmet plates, cyber spine vents, scarf & scabbard)
    _set_rest_pose(arm_obj)
    turn_tiles.append(_render_to_array(cam, (1.45, 3.30, 1.16), (0.0, 0.05, 0.98), tw, th, tmp_path, lens=55))

    turn_img = _compose_grid(turn_tiles, rows=1, cols=4, border=10)
    _save_rgba_array(turn_img, os.path.join(out_dir, 'ronin_turnaround.png'))

    # ------------------------------------------------------------------
    # 2. High-Res Hero Close-Up (Full Kabuto V-Crest, Glowing Cyan Visor, Oni Mask, Cuirass, Katana)
    # ------------------------------------------------------------------
    _set_action_frame(arm_obj, actions, 'Ronin_Parry', 7)
    close_arr = _render_to_array(cam, (-1.18, -1.98, 1.40), (0.02, -0.05, 1.32), 1080, 1080, tmp_path, lens=58)
    _save_rgba_array(close_arr, os.path.join(out_dir, 'ronin_closeup.png'))

    # ------------------------------------------------------------------
    # 3. Skeletal Animation Showcase Sheet (2x4 grid, 2.5D Fighter Angle!)
    #    Row 1: Idle | Run | Jump | Parry
    #    Row 2: Jab1 Slash | Jab3 Thrust | UpSlash | IaiDash
    # ------------------------------------------------------------------
    aw, ah = 620, 620
    anim_shots = [
        ('Ronin_Idle',    1,  (-2.55, -1.85, 1.05), (0.0, -0.05, 0.92)),
        ('Ronin_Run',     4,  (-2.85, -1.55, 1.05), (0.0, -0.05, 0.92)),
        ('Ronin_Jump',    4,  (-2.75, -1.65, 1.12), (0.0,  0.00, 1.00)),
        ('Ronin_Parry',   7,  (-2.15, -2.25, 1.08), (0.0, -0.06, 0.95)),
        ('Ronin_Jab1',    9,  (-2.60, -1.95, 1.06), (0.0, -0.15, 0.95)),
        ('Ronin_Jab3',    12, (-3.15, -1.55, 1.02), (0.0, -0.35, 0.88)),
        ('Ronin_UpSlash', 11, (-2.85, -1.95, 1.25), (0.0, -0.05, 1.15)),
        ('Ronin_IaiDash', 14, (-2.95, -1.75, 0.98), (0.0, -0.15, 0.86)),
    ]
    anim_tiles = []
    for act_name, frame, cloc, ctgt in anim_shots:
        _set_action_frame(arm_obj, actions, act_name, frame)
        anim_tiles.append(_render_to_array(cam, cloc, ctgt, aw, ah, tmp_path, lens=50))

    anim_img = _compose_grid(anim_tiles, rows=2, cols=4, border=10)
    _save_rgba_array(anim_img, os.path.join(out_dir, 'ronin_animations.png'))

    # ------------------------------------------------------------------
    # 4. Sequential Motion Strip (2x4: Top = Run Cycle 4 phases, Bottom = IaiDash & Victory)
    # ------------------------------------------------------------------
    strip_shots = [
        # Row 1: Smooth 4-phase Run Cycle
        ('Ronin_Run', 1,  (-3.0, -1.3, 1.02), (0.0, 0.0, 0.90)),
        ('Ronin_Run', 7,  (-3.0, -1.3, 1.02), (0.0, 0.0, 0.90)),
        ('Ronin_Run', 13, (-3.0, -1.3, 1.02), (0.0, 0.0, 0.90)),
        ('Ronin_Run', 19, (-3.0, -1.3, 1.02), (0.0, 0.0, 0.90)),
        # Row 2: IaiDash anticipation -> cut, plus Hitstun & Victory
        ('Ronin_IaiDash', 8,  (-2.7, -1.6, 0.96), (0.0, -0.05, 0.82)),
        ('Ronin_IaiDash', 14, (-2.9, -1.6, 0.96), (0.0, -0.15, 0.84)),
        ('Ronin_Hitstun', 4,  (-2.7, -1.6, 1.05), (0.0,  0.05, 0.95)),
        ('Ronin_Victory', 1,  (-1.9, -2.5, 1.12), (0.0,  0.00, 0.98)),
    ]
    strip_tiles = []
    for act_name, frame, cloc, ctgt in strip_shots:
        _set_action_frame(arm_obj, actions, act_name, frame)
        strip_tiles.append(_render_to_array(cam, cloc, ctgt, 560, 560, tmp_path, lens=50))

    strip_img = _compose_grid(strip_tiles, rows=2, cols=4, border=10)
    _save_rgba_array(strip_img, os.path.join(out_dir, 'ronin_motion_strip.png'))

    # Cleanup temp tile
    if os.path.exists(tmp_path):
        try:
            os.remove(tmp_path)
        except OSError:
            pass

    # Restore Idle frame 1 in saved file
    _set_action_frame(arm_obj, actions, 'Ronin_Idle', 1)
