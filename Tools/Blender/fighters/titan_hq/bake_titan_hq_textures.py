"""
bake_titan_hq_textures.py - Automated 2048x2048 Substance-Painter-grade PBR Texture Baker
for Titan HQ (Body + Hydraulic Jet Hammer) using Blender Cycles OPTIX GPU!

Bakes & saves 5 clean PBR maps per mesh:
  - <prefix>_Albedo.png     (sRGB: weathered paint + Bevel-curvature metallic edge chips + baked AO grime)
  - <prefix>_Metallic.png   (Non-Color: exact per-pixel metalness from Kevlar -> Composite -> Chrome)
  - <prefix>_Roughness.png  (Non-Color: matte dusty armor + glossy chipped edges + mirror chrome/visor)
  - <prefix>_Normal.png     (Non-Color Tangent Space: Kevlar weave + brushed grain + scratches + edge bevels)
  - <prefix>_Emission.png   (sRGB: glowing amber HUD visor, sternum core, wrist HUD, dorsal core, hammer vents)

Replaces multi-slot procedural shaders with ONE clean PBR Image-Texture material per mesh so
ALL details (edge wear, scratches, AO shadows, Kevlar weave, heat-blued nozzle) render crisply in
Blender EEVEE Material Preview, Cycles, AND future Unity 6 URP!
"""
import math
import os
import bpy
import numpy as np


def _ensure_cycles_gpu_for_bake(samples=16):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = samples
    sc.cycles.use_adaptive_sampling = False
    sc.cycles.use_denoising = False
    sc.cycles.max_bounces = 2
    sc.cycles.diffuse_bounces = 1
    sc.cycles.glossy_bounces = 1
    sc.render.bake.use_selected_to_active = False
    sc.render.bake.margin = 16
    sc.render.bake.margin_type = 'EXTEND'
    sc.render.bake.use_clear = True

    prefs = bpy.context.preferences.addons['cycles'].preferences
    for dev_type in ('OPTIX', 'CUDA'):
        try:
            prefs.compute_device_type = dev_type
            prefs.refresh_devices()
            gpus = [d for d in prefs.devices if d.type == dev_type]
            if gpus:
                for d in prefs.devices:
                    d.use = (d.type == dev_type)
                sc.cycles.device = 'GPU'
                break
        except Exception:
            pass


def _prepare_mesh_for_bake(obj):
    """Applies Subsurf/EdgeSplit cleanly (in Rest Pose, keeping Armature intact!) and generates clean UVs."""
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    # Apply Subsurf or EdgeSplit before Armature so skinning weights remain 100% intact & UVs don't stretch!
    for mname in ('Subsurf', 'EdgeSplit'):
        mod = obj.modifiers.get(mname)
        if mod is not None:
            bpy.ops.object.modifier_move_to_index(modifier=mname, index=0)
            bpy.ops.object.modifier_apply(modifier=mname)

    # Ensure active UV map and run clean Smart UV Project (zero overlapping islands!)
    if not obj.data.uv_layers:
        obj.data.uv_layers.new(name='UVMap')
    obj.data.uv_layers.active_index = 0

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60.0), island_margin=0.004, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    print(f"[Bake] UV-unwrapped {obj.name}: {len(obj.data.vertices)} verts, {len(obj.data.polygons)} polys")


def _new_bake_image(name, res, is_data=False):
    img = bpy.data.images.get(name)
    if img is not None:
        bpy.data.images.remove(img)
    img = bpy.data.images.new(name, width=res, height=res, alpha=False, float_buffer=is_data)
    img.colorspace_settings.name = 'Non-Color' if is_data else 'sRGB'
    return img


def _set_active_bake_image(obj, img):
    """Places and selects an unconnected Image Texture node referencing `img` in every material on `obj`."""
    for slot in obj.material_slots:
        mat = slot.material
        if mat is None or not mat.use_nodes:
            continue
        nt = mat.node_tree
        bnode = nt.nodes.get('_BakeTargetImg')
        if bnode is None:
            bnode = nt.nodes.new('ShaderNodeTexImage')
            bnode.name = '_BakeTargetImg'
        bnode.image = img
        for n in nt.nodes:
            n.select = False
        bnode.select = True
        nt.nodes.active = bnode


def _wire_channel_to_emission(obj, channel_name):
    """
    Temporarily routes each material's Principled BSDF input (`Base Color`, `Metallic`, `Roughness`, or `Emission Color`)
    straight into an Emission node -> Material Output so Cycles EMIT bake captures exact lossless values
    even for 100% metallic surfaces (where DIFFUSE bake would turn black!).
    Returns restore list.
    """
    saved = []
    for slot in obj.material_slots:
        mat = slot.material
        if mat is None or not mat.use_nodes:
            continue
        nt = mat.node_tree
        out = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'), None)
        bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        if out is None or bsdf is None:
            continue

        # Save existing surface link
        orig_links = [(l.from_socket, l.to_socket) for l in out.inputs['Surface'].links]
        em = nt.nodes.new('ShaderNodeEmission')
        em.name = '_TmpBakeEmit'

        if channel_name == 'EMIT_MASK':
            # Capture true emissive color scaled by strength/6.5 (non-emissive mats -> pure black!)
            st = bsdf.inputs['Emission Strength'].default_value
            if st > 0.05:
                col = bsdf.inputs['Emission Color'].default_value
                em.inputs['Color'].default_value = (col[0], col[1], col[2], 1.0)
                em.inputs['Strength'].default_value = min(1.0, st / 6.5)
            else:
                em.inputs['Color'].default_value = (0.0, 0.0, 0.0, 1.0)
                em.inputs['Strength'].default_value = 0.0
        else:
            inp = bsdf.inputs[channel_name]
            if inp.is_linked:
                src_sock = inp.links[0].from_socket
                nt.links.new(src_sock, em.inputs['Color'])
            else:
                val = inp.default_value
                if isinstance(val, (float, int)):
                    em.inputs['Color'].default_value = (float(val), float(val), float(val), 1.0)
                else:
                    em.inputs['Color'].default_value = (val[0], val[1], val[2], 1.0)
            em.inputs['Strength'].default_value = 1.0

        for l in list(out.inputs['Surface'].links):
            nt.links.remove(l)
        nt.links.new(em.outputs['Emission'], out.inputs['Surface'])
        saved.append((nt, out, em, orig_links))
    return saved


def _restore_materials(saved):
    for nt, out, em, orig_links in saved:
        for l in list(out.inputs['Surface'].links):
            nt.links.remove(l)
        nt.nodes.remove(em)
        for from_s, to_s in orig_links:
            nt.links.new(from_s, to_s)


def _save_image_png(img, path, is_srgb=True):
    img.filepath_raw = path
    img.file_format = 'PNG'
    sc = bpy.context.scene
    old_vt = sc.view_settings.view_transform
    old_look = sc.view_settings.look
    old_exp = sc.view_settings.exposure
    # Save raw linear/sRGB texture data WITHOUT AgX tone-mapping distortion!
    sc.view_settings.view_transform = 'Standard'
    try:
        sc.view_settings.look = 'None'
    except Exception:
        pass
    sc.view_settings.exposure = 0.0
    img.save_render(path) if False else img.save()
    sc.view_settings.view_transform = old_vt
    try:
        sc.view_settings.look = old_look
    except Exception:
        pass
    sc.view_settings.exposure = old_exp


def _bake_single_object(obj, prefix, tex_dir, res=2048):
    """Bakes full 2K PBR texture set (Albedo+AO, Metallic, Roughness, Normal, Emission) for `obj`."""
    os.makedirs(tex_dir, exist_ok=True)
    _prepare_mesh_for_bake(obj)

    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    # Temporary clean white world for accurate AO baking
    sc = bpy.context.scene
    old_world = sc.world
    w_ao = bpy.data.worlds.new('_TmpAOWorld')
    w_ao.use_nodes = True
    bg = w_ao.node_tree.nodes.get('Background')
    if bg:
        bg.inputs['Color'].default_value = (1.0, 1.0, 1.0, 1.0)
        bg.inputs['Strength'].default_value = 1.0
    sc.world = w_ao

    # 1. Bake Albedo (Base Color via EMIT so metals + dielectrics both bake cleanly!)
    _ensure_cycles_gpu_for_bake(samples=8)
    img_alb = _new_bake_image(f'{prefix}_Albedo', res, is_data=False)
    _set_active_bake_image(obj, img_alb)
    sv = _wire_channel_to_emission(obj, 'Base Color')
    bpy.ops.object.bake(type='EMIT')
    _restore_materials(sv)

    # 2. Bake Metallic (via EMIT Non-Color)
    _ensure_cycles_gpu_for_bake(samples=4)
    img_met = _new_bake_image(f'{prefix}_Metallic', res, is_data=True)
    _set_active_bake_image(obj, img_met)
    sv = _wire_channel_to_emission(obj, 'Metallic')
    bpy.ops.object.bake(type='EMIT')
    _restore_materials(sv)

    # 3. Bake Roughness (via EMIT Non-Color)
    img_rgh = _new_bake_image(f'{prefix}_Roughness', res, is_data=True)
    _set_active_bake_image(obj, img_rgh)
    sv = _wire_channel_to_emission(obj, 'Roughness')
    bpy.ops.object.bake(type='EMIT')
    _restore_materials(sv)

    # 4. Bake Emission mask
    img_emi = _new_bake_image(f'{prefix}_Emission', res, is_data=False)
    _set_active_bake_image(obj, img_emi)
    sv = _wire_channel_to_emission(obj, 'EMIT_MASK')
    bpy.ops.object.bake(type='EMIT')
    _restore_materials(sv)

    # 5. Bake Real Cycles Ambient Occlusion (crevice grime & panel seam depth!)
    _ensure_cycles_gpu_for_bake(samples=16)
    sc.cycles.ao_bounces = 1
    img_ao = _new_bake_image(f'{prefix}_AO', res, is_data=True)
    _set_active_bake_image(obj, img_ao)
    bpy.ops.object.bake(type='AO')

    # 6. Bake Tangent-Space Normal Map (Kevlar weave + micro-grain + scratches + edge bevels!)
    _ensure_cycles_gpu_for_bake(samples=12)
    img_nrm = _new_bake_image(f'{prefix}_Normal', res, is_data=True)
    _set_active_bake_image(obj, img_nrm)
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')

    # Composite crisp crevice AO softly into Albedo (leaving emissive pixels untouched!)
    alb_px = np.array(img_alb.pixels[:], dtype=np.float32).reshape((res, res, 4))
    ao_px = np.array(img_ao.pixels[:], dtype=np.float32).reshape((res, res, 4))[:, :, 0:1]
    emi_px = np.array(img_emi.pixels[:], dtype=np.float32).reshape((res, res, 4))
    is_emissive = np.clip(np.max(emi_px[:, :, :3], axis=2, keepdims=True) * 4.0, 0.0, 1.0)

    # Deepen crevices softly: ao_factor in [0.42 .. 1.0], ignored on glowing parts
    ao_mult = (0.42 + 0.58 * np.clip(ao_px, 0.0, 1.0) ** 1.15)
    ao_mult = ao_mult * (1.0 - is_emissive) + is_emissive
    alb_px[:, :, :3] = np.clip(alb_px[:, :, :3] * ao_mult, 0.0, 1.0)
    img_alb.pixels.foreach_set(alb_px.ravel())

    # Also raise roughness slightly in occluded crevices (grime is matte!)
    rgh_px = np.array(img_rgh.pixels[:], dtype=np.float32).reshape((res, res, 4))
    crevice_grime = (1.0 - np.clip(ao_px, 0.0, 1.0)) * 0.24
    rgh_px[:, :, :3] = np.clip(rgh_px[:, :, :3] + crevice_grime, 0.05, 0.96)
    img_rgh.pixels.foreach_set(rgh_px.ravel())

    # Save all 5 crisp PNG maps to disk!
    paths = {}
    for key, im in [
        ('Albedo', img_alb),
        ('Metallic', img_met),
        ('Roughness', img_rgh),
        ('Normal', img_nrm),
        ('Emission', img_emi),
    ]:
        p = os.path.join(tex_dir, f'{prefix}_{key}.png')
        im.filepath_raw = p
        im.file_format = 'PNG'
        im.save()
        paths[key] = p
        print(f"[Bake] Saved 2K map: {p}")

    # Cleanup temp AO image & world
    bpy.data.images.remove(img_ao)
    sc.world = old_world
    bpy.data.worlds.remove(w_ao)

    # 7. Assign ONE clean PBR Image-Texture Material to `obj` (works identically in EEVEE, Cycles & Unity!)
    pbr_mat = bpy.data.materials.new(f'{prefix}_PBR')
    pbr_mat.use_nodes = True
    nt = pbr_mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
    nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])

    def load_tex_node(key, is_data, loc):
        im = bpy.data.images.load(paths[key], check_existing=False)
        im.colorspace_settings.name = 'Non-Color' if is_data else 'sRGB'
        tn = nt.nodes.new('ShaderNodeTexImage')
        tn.image = im
        tn.location = loc
        return tn

    t_alb = load_tex_node('Albedo', False, (-450, 320))
    t_met = load_tex_node('Metallic', True, (-450, 60))
    t_rgh = load_tex_node('Roughness', True, (-450, -200))
    t_nrm = load_tex_node('Normal', True, (-550, -480))
    t_emi = load_tex_node('Emission', False, (-450, -760))

    nrm_node = nt.nodes.new('ShaderNodeNormalMap')
    nrm_node.location = (-200, -480)
    nrm_node.inputs['Strength'].default_value = 1.0
    nt.links.new(t_nrm.outputs['Color'], nrm_node.inputs['Color'])

    nt.links.new(t_alb.outputs['Color'], bsdf.inputs['Base Color'])
    nt.links.new(t_met.outputs['Color'], bsdf.inputs['Metallic'])
    nt.links.new(t_rgh.outputs['Color'], bsdf.inputs['Roughness'])
    nt.links.new(nrm_node.outputs['Normal'], bsdf.inputs['Normal'])
    nt.links.new(t_emi.outputs['Color'], bsdf.inputs['Emission Color'])
    bsdf.inputs['Emission Strength'].default_value = 6.0

    # Replace all material slots with the single crisp 2K PBR material!
    obj.data.materials.clear()
    obj.data.materials.append(pbr_mat)
    # Remove unused bake temp images
    for im in (img_alb, img_met, img_rgh, img_nrm, img_emi):
        if im.users == 0:
            bpy.data.images.remove(im)

    return pbr_mat, paths


def bake_all_titan_hq_textures(arm_obj, body_obj, hammer_obj, tex_dir, res=2048):
    """Puts armature in Rest Pose, bakes 2K PBR maps for Body & Hammer, and packs images."""
    prev_pose = arm_obj.data.pose_position
    arm_obj.data.pose_position = 'REST'
    bpy.context.view_layer.update()

    # Hide the other mesh during each bake so hammer doesn't cast AO shadow onto body & vice versa!
    hammer_obj.hide_render = True
    body_obj.hide_render = False
    _bake_single_object(body_obj, 'TitanHQ_Body', tex_dir, res=res)

    body_obj.hide_render = True
    hammer_obj.hide_render = False
    _bake_single_object(hammer_obj, 'TitanHQ_Hammer', tex_dir, res=res)

    body_obj.hide_render = False
    hammer_obj.hide_render = False
    arm_obj.data.pose_position = prev_pose
    bpy.context.view_layer.update()

    # Pack all baked 2K PBR textures cleanly inside .blend!
    bpy.ops.file.pack_all()
    print(f"[Bake] Packed all 2K PBR maps cleanly into scene!")
