r"""
build_ronin.py - Builds the complete rigged & animated Ronin cyber-samurai .blend
and renders high-res studio preview sheets (WITHOUT exporting to Assets/ until approved).

Run:
  "F:\Steam\steamapps\common\Blender\blender.exe" --background --factory-startup --python "f:\007\Tools\Blender\fighters\ronin\build_ronin.py" -- [--samples 48] [--no-render]
"""
import os
import sys
import time
import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.dont_write_bytecode = True
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import ronin_materials
import ronin_mesh
import ronin_anim
import render_preview


def clear_scene():
    # Keep standard Blender UI workspaces (Layout / Animation / Shading) so opening ronin.blend in GUI is pleasant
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


def main():
    t0 = time.time()
    argv = sys.argv
    args = argv[argv.index('--') + 1:] if '--' in argv else []
    samples = 44
    do_render = True
    export_fbx_path = None
    for i, a in enumerate(args):
        if a == '--samples' and i + 1 < len(args):
            samples = int(args[i + 1])
        elif a == '--no-render':
            do_render = False
        elif a == '--export-fbx' and i + 1 < len(args):
            export_fbx_path = args[i + 1]

    clear_scene()

    # Create dedicated Ronin collection
    coll = bpy.data.collections.new('Ronin')
    bpy.context.scene.collection.children.link(coll)

    print("[Ronin] Creating PBR materials...")
    mats = ronin_materials.create_materials()

    print("[Ronin] Building stylized cyber-samurai mesh + Humanoid Armature...")
    arm_obj, body_obj, katana_obj, joints = ronin_mesh.build_ronin(mats, collection=coll)

    v_body = len(body_obj.data.vertices)
    f_body = len(body_obj.data.polygons)
    v_kat = len(katana_obj.data.vertices)
    f_kat = len(katana_obj.data.polygons)
    print(f"[Ronin] Mesh stats: Body={v_body} verts / {f_body} polys, Katana={v_kat} verts / {f_kat} polys, Bones={len(arm_obj.data.bones)}")

    print("[Ronin] Generating 14 fluid skeletal combat animations (30 FPS, dense per-frame IK)...")
    actions = ronin_anim.build_all_animations(arm_obj)
    print(f"[Ronin] Created {len(actions)} Actions: {', '.join(actions.keys())}")

    # Set up studio lighting, camera, and nice playback range BEFORE saving so GUI looks great immediately!
    cam = render_preview._setup_studio_scene()
    render_preview._aim_camera(cam, (-1.95, -2.95, 1.12), (0.0, -0.05, 0.92), lens=55)
    sc = bpy.context.scene
    sc.frame_start = 1
    sc.frame_end = 24
    sc.frame_set(1)

    # Select Armature & switch bottom Dope Sheet to Action Editor so switching clips is 1 click
    bpy.ops.object.select_all(action='DESELECT')
    arm_obj.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == 'VIEW_3D':
                for space in area.spaces:
                    if space.type == 'VIEW_3D':
                        space.shading.type = 'MATERIAL'
                        space.overlay.show_bones = False
            elif area.type == 'DOPESHEET_EDITOR':
                area.spaces.active.mode = 'ACTION'

    blend_path = os.path.join(HERE, 'ronin.blend')
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[Ronin] Saved blend file: {blend_path}")

    if export_fbx_path:
        os.makedirs(os.path.dirname(export_fbx_path), exist_ok=True)
        # Select ONLY Ronin_Armature + Ronin_Body + Ronin_Katana (exclude Studio lights/floor/camera!)
        bpy.ops.object.select_all(action='DESELECT')
        for o in (arm_obj, body_obj, katana_obj):
            o.hide_set(False)
            o.select_set(True)
        bpy.context.view_layer.objects.active = arm_obj

        # Unmute NLA tracks briefly or use bake_anim_use_all_actions so ALL 14 Actions export cleanly as FBX clips!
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
        for tr in arm_obj.animation_data.nla_tracks:
            tr.mute = True
        print(f"[Ronin] Exported rigged & animated FBX to: {export_fbx_path}")

    if do_render:
        preview_dir = os.path.join(HERE, 'preview')
        print(f"[Ronin] Rendering Cycles GPU studio preview sheets ({samples} samples)...")
        render_preview.render_all_previews(arm_obj, actions, preview_dir, samples=samples)

    print(f"[Ronin] Done in {time.time() - t0:.1f}s!")


if __name__ == '__main__':
    main()
