"""
export_titan_hq_unity.py - Exports the approved 2K PBR-textured Titan HQ (.blend) to Unity 6 URP:
  - Packs Unity URP Lit MetallicSmoothness maps (RGB = Metallic, A = 1.0 - Roughness)
  - Copies all 8 2048x2048 PNG PBR maps to Assets/_Game/Resources/Smash/Fighters/Titan/Textures/
  - Exports Titan.fbx (with all 14 skeletal combat animations & clean UVs)
  - Writes materials.json referencing TitanHQ_Body_PBR & TitanHQ_Hammer_PBR with PBR texture maps
"""
import json
import os
import shutil
import bpy
import numpy as np

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
BLEND_PATH = os.path.join(SCRIPT_DIR, 'titan_hq.blend')
SRC_TEX_DIR = os.path.join(SCRIPT_DIR, 'textures')

UNITY_FIGHTER_DIR = r'F:\007\Assets\_Game\Resources\Smash\Fighters\Titan'
UNITY_TEX_DIR = os.path.join(UNITY_FIGHTER_DIR, 'Textures')
UNITY_MAT_DIR = os.path.join(UNITY_FIGHTER_DIR, 'Materials')
UNITY_FBX_PATH = os.path.join(UNITY_FIGHTER_DIR, 'Titan.fbx')
UNITY_MANIFEST_PATH = os.path.join(UNITY_FIGHTER_DIR, 'materials.json')


def _pack_metallic_smoothness(met_path, rgh_path, out_path):
    """Packs Unity URP Lit _MetallicGlossMap: RGB = Metallic, Alpha = 1.0 - Roughness."""
    im_m = bpy.data.images.load(met_path, check_existing=False)
    im_r = bpy.data.images.load(rgh_path, check_existing=False)
    w, h = im_m.size[0], im_m.size[1]

    m_px = np.array(im_m.pixels[:], dtype=np.float32).reshape((h, w, 4))
    r_px = np.array(im_r.pixels[:], dtype=np.float32).reshape((h, w, 4))

    out = np.zeros((h, w, 4), dtype=np.float32)
    met = np.clip(m_px[:, :, 0], 0.0, 1.0)
    smooth = np.clip(1.0 - r_px[:, :, 0], 0.0, 1.0)
    out[:, :, 0] = met
    out[:, :, 1] = met
    out[:, :, 2] = met
    out[:, :, 3] = smooth

    im_out = bpy.data.images.new('_TmpMetSmooth', width=w, height=h, alpha=True)
    im_out.colorspace_settings.name = 'Non-Color'
    im_out.pixels.foreach_set(out.ravel())
    im_out.filepath_raw = out_path
    im_out.file_format = 'PNG'
    im_out.save()

    bpy.data.images.remove(im_m)
    bpy.data.images.remove(im_r)
    bpy.data.images.remove(im_out)
    print(f"[ExportUnity] Packed MetallicSmoothness: {out_path} ({w}x{h})")


def main():
    os.makedirs(UNITY_TEX_DIR, exist_ok=True)
    os.makedirs(UNITY_MAT_DIR, exist_ok=True)

    # Open the approved 2K-textured titan_hq.blend
    bpy.ops.wm.open_mainfile(filepath=BLEND_PATH)

    # 1. Copy Albedo / Normal / Emission & pack MetallicSmoothness for Body and Hammer
    for prefix in ('TitanHQ_Body', 'TitanHQ_Hammer'):
        for key in ('Albedo', 'Normal', 'Emission'):
            src = os.path.join(SRC_TEX_DIR, f'{prefix}_{key}.png')
            dst = os.path.join(UNITY_TEX_DIR, f'{prefix}_{key}.png')
            shutil.copy2(src, dst)
            print(f"[ExportUnity] Copied: {dst}")
        _pack_metallic_smoothness(
            os.path.join(SRC_TEX_DIR, f'{prefix}_Metallic.png'),
            os.path.join(SRC_TEX_DIR, f'{prefix}_Roughness.png'),
            os.path.join(UNITY_TEX_DIR, f'{prefix}_MetallicSmoothness.png'),
        )

    # 2. Clean up old batch-1 primitive Titan materials so no stale .mat clutter remains
    for fname in os.listdir(UNITY_MAT_DIR):
        if fname.startswith('Titan_') and not fname.startswith('TitanHQ_'):
            try:
                os.remove(os.path.join(UNITY_MAT_DIR, fname))
            except OSError:
                pass

    # 3. Ensure Armature + Body + Hammer are selected and export clean Unity FBX with all 14 clips!
    arm = bpy.data.objects.get('TitanHQ_Armature')
    body = bpy.data.objects.get('TitanHQ_Body')
    hammer = bpy.data.objects.get('TitanHQ_JetHammer')
    assert arm and body and hammer, "Missing TitanHQ objects in titan_hq.blend!"

    # Ensure Idle action is active and Pose mode is active for animation baking
    arm.data.pose_position = 'POSE'
    idle_act = bpy.data.actions.get('Titan_Idle')
    if idle_act:
        arm.animation_data.action = idle_act
    bpy.context.scene.frame_set(1)

    bpy.ops.object.select_all(action='DESELECT')
    for obj in (arm, body, hammer):
        obj.hide_viewport = False
        obj.hide_render = False
        obj.select_set(True)
    bpy.context.view_layer.objects.active = arm

    bpy.ops.export_scene.fbx(
        filepath=UNITY_FBX_PATH,
        use_selection=True,
        object_types={'ARMATURE', 'MESH'},
        use_mesh_modifiers=False,  # Subsurf/EdgeSplit already applied; keep Armature modifier cleanly!
        mesh_smooth_type='FACE',
        add_leaf_bones=False,
        primary_bone_axis='Y',
        secondary_bone_axis='X',
        armature_nodetype='NULL',
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0,
        axis_forward='-Z',
        axis_up='Y',
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=False,
        path_mode='AUTO',
    )
    print(f"[ExportUnity] Exported FBX: {UNITY_FBX_PATH}")

    # 4. Write Unity PBR materials.json manifest
    manifest = {
        "materials": [
            {
                "name": "TitanHQ_Body_PBR",
                "baseColor": [1.0, 1.0, 1.0],
                "metallic": 1.0,
                "smoothness": 1.0,
                "emission": [4.5, 4.5, 4.5],
                "albedoTex": "Textures/TitanHQ_Body_Albedo.png",
                "metallicSmoothnessTex": "Textures/TitanHQ_Body_MetallicSmoothness.png",
                "normalTex": "Textures/TitanHQ_Body_Normal.png",
                "emissionTex": "Textures/TitanHQ_Body_Emission.png",
                "normalScale": 1.0
            },
            {
                "name": "TitanHQ_Hammer_PBR",
                "baseColor": [1.0, 1.0, 1.0],
                "metallic": 1.0,
                "smoothness": 1.0,
                "emission": [5.0, 5.0, 5.0],
                "albedoTex": "Textures/TitanHQ_Hammer_Albedo.png",
                "metallicSmoothnessTex": "Textures/TitanHQ_Hammer_MetallicSmoothness.png",
                "normalTex": "Textures/TitanHQ_Hammer_Normal.png",
                "emissionTex": "Textures/TitanHQ_Hammer_Emission.png",
                "normalScale": 1.0
            }
        ]
    }
    with open(UNITY_MANIFEST_PATH, 'w', encoding='utf-8') as f:
        json.dump(manifest, f, indent=2)
    print(f"[ExportUnity] Wrote manifest: {UNITY_MANIFEST_PATH}")


if __name__ == '__main__':
    main()
