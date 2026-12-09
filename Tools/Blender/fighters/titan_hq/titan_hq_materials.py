"""
titan_hq_materials.py (v2 - Substance-Painter-Grade Procedural Cycles Materials for 2K PBR Baking!)
-------------------------------------------------------------------------------------------------
Upgrades edge wear from weak vertex Pointiness to true `ShaderNodeBevel` geometric curvature
(`1.0 - dot(TrueNormal, BevelNormal)`) modulated by dual-scale scratch/scuff noise + deep Cycles
Ambient Occlusion crevice grime + micro-brushed directional titanium grain + tactile Kevlar weave!
Designed BOTH for Cycles renders AND for baking crisp 2048x2048 PBR Texture Maps (Albedo, Metallic,
Roughness, Normal, Emission) that look rich & detailed in Blender EEVEE Material Preview AND Unity!
"""
import bpy


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def rgb_lin(r, g, b):
    return (srgb_to_linear(r), srgb_to_linear(g), srgb_to_linear(b), 1.0)


def _new_mat(name):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
    nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])
    return mat, nt, bsdf


def _make_weathered_armor(name, base_srgb, edge_srgb, metallic, rough_base, rough_edge,
                          grime_dark=0.28, noise_scale=24.0, bevel_rad=0.022, wear_gain=24.0):
    """
    Substance-Painter-style battle-worn military composite armor shader:
      1. Strong geometric curvature edge mask via `pow(clamp(wear_gain * (1 - dot(N, BevelN))), 0.6)`
      2. High-contrast battle scuff, paint-chip & directional metallic scratch breakup
      3. Deep Cycles Ambient Occlusion crevice grime darkening
      4. Rich tactile Albedo mottling + wide Roughness grime variation + strong Normal micro-scratches!
    """
    mat, nt, bsdf = _new_mat(name)
    tc = nt.nodes.new('ShaderNodeTexCoord')
    geom = nt.nodes.new('ShaderNodeNewGeometry')

    # --- 1. Strong Geometric Curvature Edge-Wear Mask (Bevel Normal vs Surface Normal!) ---
    bev = nt.nodes.new('ShaderNodeBevel')
    bev.samples = 8
    bev.inputs['Radius'].default_value = bevel_rad

    dot_n = nt.nodes.new('ShaderNodeVectorMath')
    dot_n.operation = 'DOT_PRODUCT'
    nt.links.new(geom.outputs['Normal'], dot_n.inputs[0])
    nt.links.new(bev.outputs['Normal'], dot_n.inputs[1])

    inv_dot = nt.nodes.new('ShaderNodeMath')
    inv_dot.operation = 'SUBTRACT'
    inv_dot.inputs[0].default_value = 1.0
    nt.links.new(dot_n.outputs['Value'], inv_dot.inputs[1])

    curv_gain = nt.nodes.new('ShaderNodeMath')
    curv_gain.operation = 'MULTIPLY'
    curv_gain.inputs[1].default_value = wear_gain
    curv_gain.use_clamp = True
    nt.links.new(inv_dot.outputs['Value'], curv_gain.inputs[0])

    curv_pow = nt.nodes.new('ShaderNodeMath')
    curv_pow.operation = 'POWER'
    curv_pow.inputs[1].default_value = 0.58
    curv_pow.use_clamp = True
    nt.links.new(curv_gain.outputs['Value'], curv_pow.inputs[0])

    # --- 2. Multi-Scale Battle Scuff, Paint-Chip & Directional Scratch Noise ---
    n_macro = nt.nodes.new('ShaderNodeTexNoise')
    n_macro.inputs['Scale'].default_value = noise_scale
    n_macro.inputs['Detail'].default_value = 12.0
    n_macro.inputs['Roughness'].default_value = 0.72
    nt.links.new(tc.outputs['Object'], n_macro.inputs['Vector'])

    # Directional battle scratches across plates (angled)
    map_scr = nt.nodes.new('ShaderNodeMapping')
    map_scr.inputs['Rotation'].default_value = (0.35, 0.25, 0.65)
    map_scr.inputs['Scale'].default_value = (1.0, 1.0, 5.2)
    nt.links.new(tc.outputs['Object'], map_scr.inputs['Vector'])

    n_scratch = nt.nodes.new('ShaderNodeTexNoise')
    n_scratch.inputs['Scale'].default_value = noise_scale * 2.8
    n_scratch.inputs['Detail'].default_value = 10.0
    n_scratch.inputs['Roughness'].default_value = 0.75
    nt.links.new(map_scr.outputs['Vector'], n_scratch.inputs['Vector'])

    n_micro = nt.nodes.new('ShaderNodeTexNoise')
    n_micro.inputs['Scale'].default_value = noise_scale * 8.5
    n_micro.inputs['Detail'].default_value = 8.0
    n_micro.inputs['Roughness'].default_value = 0.68
    nt.links.new(tc.outputs['Object'], n_micro.inputs['Vector'])

    # Organic chipped breakup along curved bevels
    chip_ramp = nt.nodes.new('ShaderNodeMapRange')
    chip_ramp.inputs['From Min'].default_value = 0.24
    chip_ramp.inputs['From Max'].default_value = 0.62
    chip_ramp.clamp = True
    nt.links.new(n_macro.outputs['Fac'], chip_ramp.inputs['Value'])

    wear_edge = nt.nodes.new('ShaderNodeMath')
    wear_edge.operation = 'MULTIPLY'
    wear_edge.use_clamp = True
    nt.links.new(curv_pow.outputs['Value'], wear_edge.inputs[0])
    nt.links.new(chip_ramp.outputs['Result'], wear_edge.inputs[1])

    # Crisp surface battle scratches across flat armor panels too!
    scr_mask = nt.nodes.new('ShaderNodeMapRange')
    scr_mask.inputs['From Min'].default_value = 0.66
    scr_mask.inputs['From Max'].default_value = 0.79
    scr_mask.inputs['To Min'].default_value = 0.0
    scr_mask.inputs['To Max'].default_value = 0.55
    scr_mask.clamp = True
    nt.links.new(n_scratch.outputs['Fac'], scr_mask.inputs['Value'])

    wear_total = nt.nodes.new('ShaderNodeMath')
    wear_total.operation = 'MAXIMUM'
    wear_total.use_clamp = True
    nt.links.new(wear_edge.outputs['Value'], wear_total.inputs[0])
    nt.links.new(scr_mask.outputs['Result'], wear_total.inputs[1])

    # --- 3. Bold Surface Weathering Mottling + Deep Cycles AO Crevice Grime ---
    mottle = nt.nodes.new('ShaderNodeMix')
    mottle.data_type = 'RGBA'
    mottle.inputs['A'].default_value = rgb_lin(base_srgb[0] * 0.64, base_srgb[1] * 0.66, base_srgb[2] * 0.70)
    mottle.inputs['B'].default_value = rgb_lin(min(1.0, base_srgb[0] * 1.32), min(1.0, base_srgb[1] * 1.32), min(1.0, base_srgb[2] * 1.36))
    nt.links.new(n_macro.outputs['Fac'], mottle.inputs['Factor'])

    ao = nt.nodes.new('ShaderNodeAmbientOcclusion')
    ao.samples = 12
    ao.inputs['Distance'].default_value = 0.10
    ao_map = nt.nodes.new('ShaderNodeMapRange')
    ao_map.inputs['From Min'].default_value = 0.20
    ao_map.inputs['From Max'].default_value = 0.92
    ao_map.clamp = True
    nt.links.new(ao.outputs['AO'], ao_map.inputs['Value'])

    ao_col = nt.nodes.new('ShaderNodeMix')
    ao_col.data_type = 'RGBA'
    ao_col.inputs['A'].default_value = rgb_lin(base_srgb[0] * grime_dark, base_srgb[1] * grime_dark, base_srgb[2] * grime_dark)
    nt.links.new(ao_map.outputs['Result'], ao_col.inputs['Factor'])
    nt.links.new(mottle.outputs['Result'], ao_col.inputs['B'])

    # Mix gleaming bare-titanium edge chips & scratches on top of AO-shaded weathered paint!
    col_mix = nt.nodes.new('ShaderNodeMix')
    col_mix.data_type = 'RGBA'
    col_mix.inputs['B'].default_value = rgb_lin(*edge_srgb)
    nt.links.new(wear_total.outputs['Value'], col_mix.inputs['Factor'])
    nt.links.new(ao_col.outputs['Result'], col_mix.inputs['A'])
    nt.links.new(col_mix.outputs['Result'], bsdf.inputs['Base Color'])

    # --- 4. Bold Metallic & Roughness Tactile Contrast (never flat!) ---
    met_mix = nt.nodes.new('ShaderNodeMapRange')
    met_mix.inputs['From Min'].default_value = 0.0
    met_mix.inputs['From Max'].default_value = 1.0
    met_mix.inputs['To Min'].default_value = metallic
    met_mix.inputs['To Max'].default_value = 0.96
    nt.links.new(wear_total.outputs['Value'], met_mix.inputs['Value'])
    nt.links.new(met_mix.outputs['Result'], bsdf.inputs['Metallic'])

    r_var = nt.nodes.new('ShaderNodeMapRange')
    r_var.inputs['From Min'].default_value = 0.22
    r_var.inputs['From Max'].default_value = 0.78
    r_var.inputs['To Min'].default_value = max(0.20, rough_base - 0.18)
    r_var.inputs['To Max'].default_value = min(0.90, rough_base + 0.24)
    nt.links.new(n_macro.outputs['Fac'], r_var.inputs['Value'])

    r_mix = nt.nodes.new('ShaderNodeMix')
    r_mix.data_type = 'FLOAT'
    r_mix.inputs['B'].default_value = rough_edge
    nt.links.new(wear_total.outputs['Value'], r_mix.inputs['Factor'])
    nt.links.new(r_var.outputs['Result'], r_mix.inputs['A'])
    nt.links.new(r_mix.outputs['Result'], bsdf.inputs['Roughness'])

    # --- 5. Bold Multi-Layer Tactile Normal Bump (Cast Grain + Deep Scratches + Chipped Paint Rim!) ---
    b_comb = nt.nodes.new('ShaderNodeMath')
    b_comb.operation = 'ADD'
    nt.links.new(n_micro.outputs['Fac'], b_comb.inputs[0])

    b_scr_w = nt.nodes.new('ShaderNodeMath')
    b_scr_w.operation = 'MULTIPLY'
    b_scr_w.inputs[1].default_value = -0.85
    nt.links.new(wear_total.outputs['Value'], b_scr_w.inputs[0])
    nt.links.new(b_scr_w.outputs['Value'], b_comb.inputs[1])

    bump = nt.nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = 0.34
    bump.inputs['Distance'].default_value = 0.0038
    nt.links.new(b_comb.outputs['Value'], bump.inputs['Height'])
    nt.links.new(bump.outputs['Normal'], bsdf.inputs['Normal'])

    mat.diffuse_color = rgb_lin(*base_srgb)
    return mat


def create_materials():
    mats = {}

    # 1. Matte Military Dark Gunmetal-Graphite Composite Armor (battle-worn titanium edge chipping!)
    mats['ArmorComposite'] = _make_weathered_armor(
        'TitanHQ_ArmorComposite',
        base_srgb=(0.175, 0.195, 0.228),
        edge_srgb=(0.64, 0.68, 0.74),
        metallic=0.38,
        rough_base=0.52,
        rough_edge=0.20,
        grime_dark=0.28,
        noise_scale=22.0,
        bevel_rad=0.022,
        wear_gain=26.0,
    )

    # 2. Darker Cast Gunmetal / Sub-Armor Frame
    mats['ArmorDark'] = _make_weathered_armor(
        'TitanHQ_ArmorDark',
        base_srgb=(0.095, 0.105, 0.125),
        edge_srgb=(0.48, 0.52, 0.58),
        metallic=0.46,
        rough_base=0.55,
        rough_edge=0.22,
        grime_dark=0.26,
        noise_scale=26.0,
        bevel_rad=0.020,
        wear_gain=22.0,
    )

    # 3. Rich Weathered Industrial Burnt-Orange Painted Trim & Hammer Impact Plate
    mats['ArmorOrange'] = _make_weathered_armor(
        'TitanHQ_ArmorOrange',
        base_srgb=(0.86, 0.30, 0.055),
        edge_srgb=(0.60, 0.64, 0.70),  # chipped orange paint reveals bright bare titanium steel!
        metallic=0.14,
        rough_base=0.48,
        rough_edge=0.20,
        grime_dark=0.32,
        noise_scale=20.0,
        bevel_rad=0.022,
        wear_gain=28.0,
    )

    # 4. Deep Charcoal Ribbed Ballistic Kevlar Undersuit & Gloves (strong tactical cross-weave!)
    mat_k, nt, bsdf = _new_mat('TitanHQ_Kevlar')
    tc = nt.nodes.new('ShaderNodeTexCoord')
    w1 = nt.nodes.new('ShaderNodeTexWave')
    w1.wave_type = 'BANDS'
    w1.bands_direction = 'DIAGONAL'
    w1.inputs['Scale'].default_value = 115.0
    w1.inputs['Distortion'].default_value = 1.2
    nt.links.new(tc.outputs['Object'], w1.inputs['Vector'])

    n_fab = nt.nodes.new('ShaderNodeTexNoise')
    n_fab.inputs['Scale'].default_value = 42.0
    n_fab.inputs['Detail'].default_value = 6.0
    nt.links.new(tc.outputs['Object'], n_fab.inputs['Vector'])

    k_col = nt.nodes.new('ShaderNodeMix')
    k_col.data_type = 'RGBA'
    k_col.inputs['A'].default_value = rgb_lin(0.042, 0.046, 0.054)
    k_col.inputs['B'].default_value = rgb_lin(0.088, 0.095, 0.108)
    nt.links.new(w1.outputs['Fac'], k_col.inputs['Factor'])
    nt.links.new(k_col.outputs['Result'], bsdf.inputs['Base Color'])

    bump = nt.nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = 0.36
    bump.inputs['Distance'].default_value = 0.0032
    nt.links.new(w1.outputs['Fac'], bump.inputs['Height'])
    nt.links.new(bump.outputs['Normal'], bsdf.inputs['Normal'])

    bsdf.inputs['Metallic'].default_value = 0.05
    bsdf.inputs['Roughness'].default_value = 0.78
    mat_k.diffuse_color = rgb_lin(0.055, 0.060, 0.070)
    mats['Kevlar'] = mat_k

    # 5. Polished Brushed Chrome Hydraulic Piston Rods & Latches
    mat_ch, nt, bsdf = _new_mat('TitanHQ_Chrome')
    bsdf.inputs['Base Color'].default_value = rgb_lin(0.84, 0.87, 0.90)
    bsdf.inputs['Metallic'].default_value = 1.0
    bsdf.inputs['Roughness'].default_value = 0.14
    mat_ch.diffuse_color = rgb_lin(0.84, 0.87, 0.90)
    mats['Chrome'] = mat_ch

    # 6. Braided Hydraulic Tubing & Rubber Boot Soles
    mat_h, nt, bsdf = _new_mat('TitanHQ_RubberHose')
    tc = nt.nodes.new('ShaderNodeTexCoord')
    wv = nt.nodes.new('ShaderNodeTexWave')
    wv.inputs['Scale'].default_value = 155.0
    nt.links.new(tc.outputs['Object'], wv.inputs['Vector'])
    bm = nt.nodes.new('ShaderNodeBump')
    bm.inputs['Strength'].default_value = 0.30
    bm.inputs['Distance'].default_value = 0.0028
    nt.links.new(wv.outputs['Fac'], bm.inputs['Height'])
    nt.links.new(bm.outputs['Normal'], bsdf.inputs['Normal'])
    bsdf.inputs['Base Color'].default_value = rgb_lin(0.065, 0.068, 0.075)
    bsdf.inputs['Metallic'].default_value = 0.16
    bsdf.inputs['Roughness'].default_value = 0.56
    mat_h.diffuse_color = rgb_lin(0.065, 0.068, 0.075)
    mats['RubberHose'] = mat_h

    # 7. Dark Polarized Ballistic Visor Glass
    mat_v, nt, bsdf = _new_mat('TitanHQ_VisorGlass')
    bsdf.inputs['Base Color'].default_value = rgb_lin(0.025, 0.032, 0.044)
    bsdf.inputs['Metallic'].default_value = 0.45
    bsdf.inputs['Roughness'].default_value = 0.06
    if 'Coat Weight' in bsdf.inputs:
        bsdf.inputs['Coat Weight'].default_value = 1.0
        bsdf.inputs['Coat Roughness'].default_value = 0.03
    mat_v.diffuse_color = rgb_lin(0.025, 0.032, 0.044)
    mats['VisorGlass'] = mat_v

    # 8. Glowing Amber HUD Optic / Sternum Core / Hammer Thermal Vents
    mat_g, nt, bsdf = _new_mat('TitanHQ_AmberGlow')
    bsdf.inputs['Base Color'].default_value = rgb_lin(1.0, 0.72, 0.14)
    bsdf.inputs['Roughness'].default_value = 0.10
    bsdf.inputs['Emission Color'].default_value = rgb_lin(1.0, 0.68, 0.10)
    bsdf.inputs['Emission Strength'].default_value = 6.5
    mat_g.diffuse_color = rgb_lin(1.0, 0.72, 0.14)
    mats['AmberGlow'] = mat_g

    # 9. Heat-Blued Iridescent Titanium Rocket Exhaust Nozzle!
    mat_hb, nt, bsdf = _new_mat('TitanHQ_HeatBlueNozzle')
    tc = nt.nodes.new('ShaderNodeTexCoord')
    noise = nt.nodes.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value = 18.0
    noise.inputs['Detail'].default_value = 7.0
    nt.links.new(tc.outputs['Object'], noise.inputs['Vector'])

    sep = nt.nodes.new('ShaderNodeSeparateXYZ')
    nt.links.new(tc.outputs['Generated'], sep.inputs['Vector'])

    mix_fac = nt.nodes.new('ShaderNodeMix')
    mix_fac.data_type = 'FLOAT'
    mix_fac.inputs['Factor'].default_value = 0.45
    nt.links.new(sep.outputs['Y'], mix_fac.inputs['A'])
    nt.links.new(noise.outputs['Fac'], mix_fac.inputs['B'])

    ramp = nt.nodes.new('ShaderNodeValToRGB')
    elts = ramp.color_ramp.elements
    elts[0].position = 0.18
    elts[0].color = rgb_lin(0.22, 0.20, 0.26)       # scorched steel base
    elts[1].position = 0.46
    elts[1].color = rgb_lin(0.24, 0.40, 0.74)       # temper cobalt blue!
    e2 = elts.new(0.68)
    e2.color = rgb_lin(0.50, 0.30, 0.60)            # heat-tint violet!
    e3 = elts.new(0.86)
    e3.color = rgb_lin(0.72, 0.50, 0.24)            # burnished bronze!
    nt.links.new(mix_fac.outputs['Result'], ramp.inputs['Fac'])
    nt.links.new(ramp.outputs['Color'], bsdf.inputs['Base Color'])

    bsdf.inputs['Metallic'].default_value = 0.94
    bsdf.inputs['Roughness'].default_value = 0.24
    mat_hb.diffuse_color = rgb_lin(0.32, 0.42, 0.64)
    mats['HeatBlueNozzle'] = mat_hb

    return mats
