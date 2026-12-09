"""
ronin_materials.py - Stylized PBR materials for Ronin (Cyber-Samurai).
Tuned for AgX color management so cyan plasma glows rich electric cyan (not clipped white)
and crimson cloth looks deep velvety samurai red (not washed-out pink).
"""
import bpy


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def rgb_lin(r, g, b):
    return (srgb_to_linear(r), srgb_to_linear(g), srgb_to_linear(b), 1.0)


def _set_input(bsdf, name, value):
    sock = bsdf.inputs.get(name)
    if sock is not None:
        sock.default_value = value


def _add_micro_bump(nt, bsdf, scale=180.0, detail=6.0, strength=0.05, roughness_var=0.04, base_rough=0.35):
    tex_coord = nt.nodes.new('ShaderNodeTexCoord')
    noise = nt.nodes.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value = scale
    noise.inputs['Detail'].default_value = detail
    noise.inputs['Roughness'].default_value = 0.6

    bump = nt.nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = strength
    bump.inputs['Distance'].default_value = 0.0018

    nt.links.new(tex_coord.outputs['Object'], noise.inputs['Vector'])
    nt.links.new(noise.outputs['Fac'], bump.inputs['Height'])
    nt.links.new(bump.outputs['Normal'], bsdf.inputs['Normal'])

    if roughness_var > 0.0:
        mr = nt.nodes.new('ShaderNodeMapRange')
        mr.inputs['From Min'].default_value = 0.25
        mr.inputs['From Max'].default_value = 0.75
        mr.inputs['To Min'].default_value = max(0.05, base_rough - roughness_var)
        mr.inputs['To Max'].default_value = min(0.98, base_rough + roughness_var)
        nt.links.new(noise.outputs['Fac'], mr.inputs['Value'])
        nt.links.new(mr.outputs['Result'], bsdf.inputs['Roughness'])


def create_materials():
    """Creates and returns a dict of Ronin's PBR materials."""
    specs = {
        # Deep tactical midnight-navy metallic carbon armor
        'Ronin_ArmorDark': dict(
            color=(0.10, 0.135, 0.21),
            metallic=0.78,
            roughness=0.28,
            coat=0.45,
            coat_rough=0.14,
            bump=(160.0, 0.035, 0.04),
        ),
        # Brushed gunmetal / titanium mechanical joints & armor trim
        'Ronin_MetalTrim': dict(
            color=(0.28, 0.33, 0.42),
            metallic=0.92,
            roughness=0.24,
            coat=0.20,
            coat_rough=0.14,
            bump=(220.0, 0.03, 0.04),
        ),
        # Matte dark carbon-weave tactical undersuit
        'Ronin_Undersuit': dict(
            color=(0.055, 0.065, 0.088),
            metallic=0.08,
            roughness=0.68,
            coat=0.0,
            coat_rough=0.5,
            bump=(360.0, 0.07, 0.05),
        ),
        # Deep lacquered samurai crimson armor plates (rich blood-red gloss)
        'Ronin_ArmorCrimson': dict(
            color=(0.64, 0.055, 0.090),
            metallic=0.42,
            roughness=0.22,
            coat=0.75,
            coat_rough=0.09,
            bump=(140.0, 0.02, 0.025),
        ),
        # Rich deep crimson woven fabric (scarf, cowl, obi sash, tsuka wrap) - NO pale sheen washout!
        'Ronin_ClothCrimson': dict(
            color=(0.56, 0.042, 0.072),
            metallic=0.0,
            roughness=0.86,
            sheen=0.10,
            bump=(480.0, 0.10, 0.05),
        ),
        # Dark indigo-charcoal hakama tactical fabric
        'Ronin_ClothDark': dict(
            color=(0.075, 0.088, 0.125),
            metallic=0.0,
            roughness=0.84,
            sheen=0.12,
            bump=(420.0, 0.08, 0.05),
        ),
        # Warm brushed samurai gold (kuwagata horns, tsuba, menuki, scarf trim)
        'Ronin_GoldAccent': dict(
            color=(0.88, 0.66, 0.22),
            metallic=0.96,
            roughness=0.20,
            coat=0.25,
            coat_rough=0.12,
            bump=(190.0, 0.02, 0.03),
        ),
        # Polished dark-mirror folded steel katana spine
        'Ronin_BladeSteel': dict(
            color=(0.52, 0.58, 0.68),
            metallic=0.98,
            roughness=0.11,
            coat=0.35,
            coat_rough=0.06,
            bump=(280.0, 0.012, 0.015),
        ),
        # Vibrant Electric Cyan visor & cyber-core (calibrated for AgX so it stays rich cyan!)
        'Ronin_GlowCyan': dict(
            color=(0.02, 0.78, 1.0),
            metallic=0.0,
            roughness=0.10,
            emission=(0.02, 0.80, 1.0),
            emission_strength=4.2,
        ),
        # Blazing Electric Cyan plasma katana edge
        'Ronin_PlasmaEdge': dict(
            color=(0.04, 0.86, 1.0),
            metallic=0.05,
            roughness=0.08,
            emission=(0.03, 0.85, 1.0),
            emission_strength=6.8,
        ),
    }

    mats = {}
    for name, s in specs.items():
        mat = bpy.data.materials.get(name)
        if mat is None:
            mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()

        out = nt.nodes.new('ShaderNodeOutputMaterial')
        bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
        nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])

        col = rgb_lin(*s['color'])
        _set_input(bsdf, 'Base Color', col)
        _set_input(bsdf, 'Metallic', s.get('metallic', 0.0))
        _set_input(bsdf, 'Roughness', s.get('roughness', 0.4))
        _set_input(bsdf, 'Coat Weight', s.get('coat', 0.0))
        _set_input(bsdf, 'Coat Roughness', s.get('coat_rough', 0.2))
        _set_input(bsdf, 'Sheen Weight', s.get('sheen', 0.0))

        if 'emission' in s:
            ecol = rgb_lin(*s['emission'])
            _set_input(bsdf, 'Emission Color', ecol)
            _set_input(bsdf, 'Emission Strength', s.get('emission_strength', 4.5))
        elif 'bump' in s:
            scale, strength, rvar = s['bump']
            _add_micro_bump(nt, bsdf, scale=scale, strength=strength,
                            roughness_var=rvar, base_rough=s.get('roughness', 0.4))

        mat.diffuse_color = col
        mats[name] = mat

    return mats
