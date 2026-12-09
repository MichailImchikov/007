"""
fighter_body.py - Sculpted base anatomy, armor plates, boots, gauntlets, capes, scarves,
ribbons, articulated wings, jetpacks, and tassets shared across all Smash fighters.
All proportions scale cleanly via width_scale (w) and limb_scale (ls) while preserving
exact ground alignment (soles at Z=0) and joint weights.
"""
import math
from mathutils import Vector
from fighter_core import ellipse_ring, frame_from_dir, smooth_step


def build_base_torso(cb, j, w=1.0, heavy_armor=False, cloth_skirt=False, glowing_core=True, chest_style='standard'):
    """Builds smooth athletic/armored torso, chest cuirass, spine armor, belt & waist tassets."""
    torso_stations = [
        (0.860, 0.108 * w, 0.092 * w, 0.010, 0.14, {'Hips': 1.0}),
        (0.920, 0.150 * w, 0.110 * w, 0.008, 0.14, {'Hips': 1.0}),
        (0.985, 0.154 * w, 0.110 * w, 0.005, 0.14, {'Hips': 0.85, 'Spine': 0.15}),
        (1.055, 0.138 * w, 0.102 * w, 0.005, 0.16, {'Hips': 0.30, 'Spine': 0.70}),
        (1.135, 0.152 * w, 0.110 * w, 0.005, 0.16, {'Spine': 0.85, 'Chest': 0.15}),
        (1.225, 0.184 * w, 0.124 * w, 0.004, 0.18, {'Spine': 0.25, 'Chest': 0.75}),
        (1.320, 0.214 * w, 0.134 * w, 0.002, 0.18, {'Chest': 1.0}),
        (1.395, 0.200 * w, 0.118 * w, 0.006, 0.16, {'Chest': 0.92, 'Neck': 0.08}),
        (1.445, 0.135 * w, 0.094 * w, 0.008, 0.10, {'Chest': 0.65, 'Neck': 0.35}),
        (1.485, 0.082 * min(1.12, w), 0.078 * min(1.12, w), 0.006, 0.06, {'Neck': 0.85, 'Chest': 0.15}),
        (1.545, 0.072 * min(1.08, w), 0.072 * min(1.08, w), 0.003, 0.04, {'Neck': 0.30, 'Head': 0.70}),
    ]
    rings, rweights = [], []
    for z, rx, ry, yoff, sq, wdict in torso_stations:
        pts = ellipse_ring(rx, ry, segs=26, squircle=sq, front_bias=0.06, back_bias=-0.04)
        rings.append([Vector((px, py + yoff, z)) for (px, py) in pts])
        rweights.append(wdict)
    cb.add_loft(rings, rweights, 'Undersuit', cap_start=True, cap_end=True, smooth=True)

    # Neck collar seal rings
    for k, zn in enumerate([1.485, 1.508]):
        r_neck = (0.084 - k * 0.004) * min(1.12, w)
        cb.add_cylinder_part(
            Vector((0, 0.005, zn - 0.008)), Vector((0, 0.005, zn + 0.008)),
            r_neck, r_neck - 0.002,
            {'Neck': 0.75, 'Chest': 0.25},
            'MetalTrim' if k == 1 else 'ArmorMain', segs=22, bevel=0.002
        )

    def _torso_radii(z):
        t = max(0.0, min(1.0, (z - 1.02) / 0.38))
        rx = (0.142 + 0.074 * smooth_step(t)) * w
        ry = (0.106 + 0.032 * math.sin(t * math.pi * 0.85)) * w
        return rx, ry

    def _curved_torso_plate(z_vals, ang_vals, r_scale, thick, y_shift, w_dict, mat, edge_mat='MetalTrim', ridge_amt=0.010):
        go, gi = [], []
        for iz, z in enumerate(z_vals):
            t = iz / max(1, len(z_vals) - 1)
            rx_base, ry_base = _torso_radii(z)
            rx, ry = rx_base * r_scale, ry_base * r_scale
            row_o, row_i = [], []
            for a in ang_vals:
                nx, ny = math.sin(a), -math.cos(a)
                ridge = ridge_amt * max(0.0, math.cos(a * 1.8)) * math.sin(t * math.pi)
                px = nx * (rx + ridge * 0.3)
                py = ny * (ry + ridge) + y_shift
                row_o.append(Vector((px, py, z)))
                row_i.append(Vector((px - nx * thick, py - ny * thick, z)))
            go.append(row_o)
            gi.append(row_i)
        cb.add_curved_plate(go, gi, w_dict, mat, smooth=True, edge_mat=edge_mat)

    thick = 0.024 if heavy_armor else 0.015
    scale_c = 1.09 if heavy_armor else 1.045
    angs_front = [math.radians(a) for a in (-78, -58, -38, -18, 0, 18, 38, 58, 78)]
    _curved_torso_plate([1.18, 1.26, 1.33, 1.41], angs_front, scale_c, thick, 0.002,
                        {'Chest': 1.0}, 'ArmorMain', edge_mat='MetalTrim', ridge_amt=0.016 if heavy_armor else 0.011)

    # Sculpted pectoral / chest accent plates
    for sign in (-1, 1):
        angs_pec = [math.radians(sign * a) for a in (10, 24, 40, 56, 68)]
        if sign < 0:
            angs_pec.reverse()
        mat_pec = 'ArmorAccent' if chest_style != 'robe' else 'Cloth'
        _curved_torso_plate([1.24, 1.31, 1.385], angs_pec, scale_c + 0.055, 0.014 if heavy_armor else 0.011, -0.004,
                            {'Chest': 1.0}, mat_pec, edge_mat='MetalTrim', ridge_amt=0.010)

    # Chest core emblem
    if glowing_core:
        cy = -0.148 * w - (0.014 if heavy_armor else 0.0)
        if chest_style == 'heavy_reactor':
            cb.add_cylinder_part(
                Vector((0, cy + 0.010, 1.31)), Vector((0, cy - 0.014, 1.31)),
                0.058 * w, 0.048 * w, {'Chest': 1.0}, 'MetalTrim', segs=8, bevel=0.004, smooth=False
            )
            cb.add_cylinder_part(
                Vector((0, cy - 0.008, 1.31)), Vector((0, cy - 0.022, 1.31)),
                0.036 * w, 0.032 * w, {'Chest': 1.0}, 'Glow', segs=12, bevel=0.002
            )
        elif chest_style == 'diamond':
            cb.add_crystal_part((0.0, cy - 0.008, 1.31), (0.032, 0.016, 0.068), (0, 0, 0), {'Chest': 1.0}, 'Glow', segs=4)
            cb.add_beveled_box((0.0, cy + 0.002, 1.31), (0.072, 0.018, 0.082), (0, math.radians(45), 0), {'Chest': 1.0}, 'MetalTrim', bevel=0.004)
        else:
            cb.add_beveled_box(
                (0.0, cy - 0.002, 1.315), (0.024 * w, 0.018, 0.105),
                (math.radians(-6), 0, 0), {'Chest': 1.0}, 'Glow', bevel=0.003,
                taper_top=(1.35, 1.0), taper_bot=(0.6, 1.0)
            )
            for sign in (-1, 1):
                cb.add_beveled_box(
                    (sign * 0.024 * w, cy + 0.002, 1.315), (0.012, 0.016, 0.120),
                    (math.radians(-6), 0, sign * math.radians(5)), {'Chest': 1.0}, 'MetalTrim', bevel=0.002
                )

    # Segmented abdomen plates
    angs_abs = [math.radians(a) for a in (-50, -32, -14, 0, 14, 32, 50)]
    for k, (z0, z1, sc, wdict) in enumerate([
        (1.132, 1.186, 1.045, {'Chest': 0.55, 'Spine': 0.45}),
        (1.076, 1.126, 1.038, {'Spine': 0.85, 'Chest': 0.15}),
        (1.020, 1.070, 1.038, {'Spine': 0.55, 'Hips': 0.45}),
    ]):
        _curved_torso_plate([z0, z1], angs_abs, sc, 0.012, 0.003,
                            wdict, 'ArmorMain' if k != 1 else 'MetalTrim', edge_mat='MetalTrim', ridge_amt=0.005)

    # Back carapace
    angs_back = [math.radians(a) for a in (110, 134, 158, 180, 202, 226, 250)]
    _curved_torso_plate([1.17, 1.26, 1.35, 1.42], angs_back, scale_c, thick, 0.006,
                        {'Chest': 1.0}, 'ArmorMain', edge_mat='MetalTrim', ridge_amt=0.008)

    # Belt / Sash + Center Buckle
    rings_belt, rw_belt = [], []
    for z, rx, ry in [(0.935, 0.164 * w, 0.122 * w), (0.975, 0.168 * w, 0.126 * w), (1.015, 0.160 * w, 0.120 * w)]:
        pts = ellipse_ring(rx, ry, segs=24, squircle=0.24)
        rings_belt.append([Vector((px, py + 0.005, z)) for (px, py) in pts])
        rw_belt.append({'Hips': 0.85, 'Spine': 0.15})
    cb.add_loft(rings_belt, rw_belt, 'ArmorAccent' if not cloth_skirt else 'Cloth', cap_start=True, cap_end=True, smooth=True)

    cb.add_beveled_box((0.0, -0.132 * w, 0.975), (0.080 * w, 0.026, 0.054), (0, 0, 0),
                       {'Hips': 0.9, 'Spine': 0.1}, 'MetalTrim', bevel=0.005)
    cb.add_beveled_box((0.0, -0.146 * w, 0.975), (0.036 * w, 0.010, 0.024), (0, 0, 0),
                       {'Hips': 0.9, 'Spine': 0.1}, 'Glow', bevel=0.002)

    # Waist tassets or robe panels (bound to Tasset_F/B/L/R if present)
    if 'Tasset_F' in j:
        mat_t0 = 'Cloth' if cloth_skirt else 'ArmorMain'
        mat_t1 = 'ArmorAccent'
        tiers = 3 if not cloth_skirt else 2
        for bname, y_sign in [('Tasset_F', -1.0), ('Tasset_B', 1.0)]:
            for tier in range(tiers):
                zc = 0.905 - tier * (0.11 if cloth_skirt else 0.068)
                yc = y_sign * (0.128 * w + tier * 0.014)
                w_pl = (0.145 + tier * 0.022) * w
                h_pl = 0.115 if cloth_skirt else 0.064
                mat = mat_t1 if tier == tiers - 1 else mat_t0
                cb.add_beveled_box(
                    (0.0, yc, zc), (w_pl, 0.016, h_pl), (y_sign * math.radians(-10), 0, 0),
                    {bname: 1.0}, mat, bevel=0.004, taper_top=(0.90, 0.9), taper_bot=(1.12, 1.0)
                )
        for bname, x_sign in [('Tasset_L', 1.0), ('Tasset_R', -1.0)]:
            for tier in range(tiers):
                zc = 0.910 - tier * (0.11 if cloth_skirt else 0.068)
                xc = x_sign * (0.168 * w + tier * 0.014)
                d_pl = (0.155 + tier * 0.018) * w
                h_pl = 0.115 if cloth_skirt else 0.066
                mat = mat_t1 if tier == 0 else mat_t0
                cb.add_beveled_box(
                    (xc, 0.005, zc), (0.016, d_pl, h_pl), (0, x_sign * math.radians(-11), 0),
                    {bname: 1.0}, mat, bevel=0.004, taper_top=(0.9, 0.92), taper_bot=(1.0, 1.10)
                )


def build_base_arms(cb, j, ls=1.0, pauldron_style='layered', gauntlet_style='standard'):
    """Builds sculpted arms, distinctive shoulder pauldrons, vambraces, hands & thumbs."""
    for s, sign in [('L', 1.0), ('R', -1.0)]:
        ua, la, ha, fg, ht = j[f'UpperArm.{s}'], j[f'LowerArm.{s}'], j[f'Hand.{s}'], j[f'Fingers.{s}'], j[f'HandTip.{s}']
        b_sh, b_ua, b_la, b_ha, b_fg = f'Shoulder.{s}', f'UpperArm.{s}', f'LowerArm.{s}', f'Hand.{s}', f'Fingers.{s}'

        ua_stations = [
            (0.00, 0.066 * ls, 0.068 * ls, 0.0, 0.0, 0.06),
            (0.24, 0.062 * ls, 0.064 * ls, 0.0, 0.0, 0.08),
            (0.55, 0.056 * ls, 0.058 * ls, 0.0, -0.005, 0.08),
            (0.85, 0.047 * ls, 0.049 * ls, 0.0, 0.0, 0.08),
            (1.00, 0.044 * ls, 0.046 * ls, 0.0, 0.0, 0.06),
        ]
        def _ua_w(t, b_sh=b_sh, b_ua=b_ua, b_la=b_la):
            if t < 0.20:
                k = t / 0.20
                return {b_sh: 0.35 * (1 - k), 'Chest': 0.25 * (1 - k), b_ua: 0.40 + 0.60 * k}
            if t > 0.85:
                k = (t - 0.85) / 0.15
                return {b_ua: 1.0 - 0.35 * k, b_la: 0.35 * k}
            return {b_ua: 1.0}
        cb.add_limb_loft(ua, la, ua_stations, _ua_w, 'Undersuit', segs=22, smooth=True)

        arm_dir = (la - ua).normalized()
        r_v, f_v, u_v = frame_from_dir(arm_dir, Vector((0, -1, 0)))
        out_hint = Vector((sign * 0.55, 0.0, 0.85)).normalized()
        if r_v.dot(out_hint) < 0:
            r_v = -r_v
        f_v = u_v.cross(r_v).normalized()
        if f_v.dot(Vector((0, -1, 0))) < 0:
            f_v = -f_v

        # Pauldron styles
        if pauldron_style == 'juggernaut':
            # Massive dome + armored flange pauldron (Titan / Pyro)
            p_center = ua + Vector((sign * 0.045, 0.0, 0.038))
            cb.add_sphere_part(p_center, (0.145 * ls, 0.140 * ls, 0.125 * ls),
                               (0, sign * math.radians(-16), 0), {b_ua: 0.85, b_sh: 0.15}, 'ArmorMain', segs=18, rings=12)
            cb.add_beveled_box(p_center + Vector((sign * 0.035, 0.0, 0.062)), (0.16 * ls, 0.18 * ls, 0.042 * ls),
                               (0, sign * math.radians(-22), 0), {b_ua: 0.85, b_sh: 0.15}, 'ArmorAccent', bevel=0.010)
            cb.add_beveled_box(p_center + Vector((sign * 0.105 * ls, -0.02, 0.02)), (0.022, 0.085 * ls, 0.026),
                               (0, sign * math.radians(-18), 0), {b_ua: 1.0}, 'Glow', bevel=0.004)
        elif pauldron_style == 'spiked':
            # Brutal horned/spiked gladiator pauldrons (Berserk)
            p_center = ua + Vector((sign * 0.04, 0.0, 0.032))
            cb.add_sphere_part(p_center, (0.132 * ls, 0.128 * ls, 0.112 * ls),
                               (0, sign * math.radians(-14), 0), {b_ua: 0.85, b_sh: 0.15}, 'ArmorMain', segs=16, rings=10)
            for sp_i, (dz, dy, ang_z) in enumerate([(0.085, 0.0, -32), (0.055, -0.055, -52), (0.055, 0.055, -52)]):
                sp_base = p_center + Vector((sign * 0.055 * ls, dy * ls, dz * ls))
                sp_tip = sp_base + Vector((sign * 0.095 * ls, dy * 0.6, 0.11 * ls))
                cb.add_cylinder_part(sp_base, sp_tip, 0.026 * ls, 0.004, {b_ua: 1.0}, 'MetalTrim' if sp_i > 0 else 'ArmorAccent', segs=8, bevel=0.0)
        elif pauldron_style == 'crystal':
            # Faceted crystalline ice-knight pauldrons (Frost)
            p_center = ua + Vector((sign * 0.035, 0.0, 0.03))
            cb.add_beveled_box(p_center, (0.17 * ls, 0.18 * ls, 0.12 * ls),
                               (0, sign * math.radians(-18), 0), {b_ua: 0.85, b_sh: 0.15}, 'ArmorMain', bevel=0.008, smooth=False)
            cb.add_crystal_part(p_center + Vector((sign * 0.045, 0.0, 0.095)), (0.048, 0.042, 0.135),
                                (0, sign * math.radians(-26), 0), {b_ua: 1.0}, 'Glow', segs=6)
            cb.add_crystal_part(p_center + Vector((sign * 0.095, -0.02, 0.035)), (0.032, 0.032, 0.092),
                                (0, sign * math.radians(-52), 0), {b_ua: 1.0}, 'ArmorAccent', segs=6)
        elif pauldron_style == 'winged':
            # Sleek curved angelic/paladin pauldrons (Valkyrie / Chronos)
            for tier in range(2):
                t0 = -0.10 + tier * 0.22
                t1 = t0 + 0.26
                rad = (0.088 + tier * 0.010) * ls
                go, gi = [], []
                angs = [math.radians(a) for a in (-78, -50, -22, 0, 22, 50, 78)]
                for tv, rf in [(t0, rad), (t1, rad + 0.015)]:
                    c = ua + u_v * (tv * (la - ua).length)
                    ro, ri = [], []
                    for a in angs:
                        n = (r_v * math.cos(a) + f_v * math.sin(a)).normalized()
                        ro.append(c + n * rf)
                        ri.append(c + n * (rf - 0.014))
                    go.append(ro)
                    gi.append(ri)
                cb.add_curved_plate(go, gi, {b_ua: 0.88, b_sh: 0.12}, 'ArmorAccent' if tier == 0 else 'ArmorMain', smooth=True, edge_mat='MetalTrim')
            cb.add_beveled_box(ua + Vector((sign * 0.06, 0.0, 0.085)), (0.12, 0.025, 0.065),
                               (0, sign * math.radians(-30), 0), {b_ua: 0.9, b_sh: 0.1}, 'ArmorAccent', bevel=0.004, taper_top=(0.5, 0.7))
        elif pauldron_style == 'sleek':
            # Minimal streamlined shoulder pad (Spark / Vector)
            cb.add_sphere_part(ua + Vector((sign * 0.02, 0.0, 0.02)), (0.085 * ls, 0.085 * ls, 0.078 * ls),
                               (0, sign * math.radians(-10), 0), {b_ua: 0.85, b_sh: 0.15}, 'ArmorMain', segs=16, rings=10)
            cb.add_beveled_box(ua + Vector((sign * 0.065 * ls, 0.0, 0.025)), (0.022, 0.085 * ls, 0.022),
                               (0, sign * math.radians(-18), 0), {b_ua: 1.0}, 'ArmorAccent', bevel=0.004)
        else:
            # Layered armored plates (Arcanus / Phantom)
            for tier in range(3):
                t0 = -0.10 + tier * 0.18
                t1 = t0 + 0.22
                rad = (0.082 + tier * 0.008) * ls
                go, gi = [], []
                angs = [math.radians(a) for a in (-72, -48, -24, 0, 24, 48, 72)]
                for tv, rf in [(t0, rad), (t1, rad + 0.011)]:
                    c = ua + u_v * (tv * (la - ua).length)
                    ro, ri = [], []
                    for a in angs:
                        n = (r_v * math.cos(a) + f_v * math.sin(a)).normalized()
                        ro.append(c + n * rf)
                        ri.append(c + n * (rf - 0.014))
                    go.append(ro)
                    gi.append(ri)
                mat = 'ArmorAccent' if tier == 0 else ('MetalTrim' if tier == 1 else 'ArmorMain')
                cb.add_curved_plate(go, gi, {b_ua: 0.88, b_sh: 0.12}, mat, smooth=True, edge_mat='MetalTrim')

        # Elbow joint cap
        cb.add_cylinder_part(la - u_v * 0.024, la + u_v * 0.024, 0.048 * ls, 0.046 * ls,
                             {b_ua: 0.5, b_la: 0.5}, 'MetalTrim', segs=18, bevel=0.004)

        # Forearm + Vambrace / Shock Gauntlets
        fa_dir = (ha - la).normalized()
        fa_len = (ha - la).length
        fa_stations = [
            (0.00, 0.044 * ls, 0.046 * ls, 0.0, 0.0, 0.08),
            (0.25, 0.050 * ls, 0.051 * ls, 0.0, 0.0, 0.10),
            (0.65, 0.041 * ls, 0.042 * ls, 0.0, 0.0, 0.12),
            (1.00, 0.034 * ls, 0.036 * ls, 0.0, 0.0, 0.12),
        ]
        def _la_w(t, b_ua=b_ua, b_la=b_la, b_ha=b_ha):
            if t < 0.15:
                k = t / 0.15
                return {b_ua: 0.35 * (1 - k), b_la: 0.65 + 0.35 * k}
            if t > 0.88:
                k = (t - 0.88) / 0.12
                return {b_la: 1.0 - 0.35 * k, b_ha: 0.35 * k}
            return {b_la: 1.0}
        cb.add_limb_loft(la, ha, fa_stations, _la_w, 'Undersuit', segs=20, smooth=True)

        g_mult = 1.45 if gauntlet_style == 'shock' else (1.22 if gauntlet_style == 'heavy' else 1.0)
        br_stations = [
            (0.18, 0.058 * ls * g_mult, 0.055 * ls * g_mult, 0.0, 0.0, 0.26),
            (0.50, 0.060 * ls * g_mult, 0.056 * ls * g_mult, 0.0, 0.0, 0.28),
            (0.86, 0.048 * ls * g_mult, 0.046 * ls * g_mult, 0.0, 0.0, 0.30),
            (0.98, 0.052 * ls * g_mult, 0.050 * ls * g_mult, 0.0, 0.0, 0.30),
        ]
        br_mat = 'ArmorAccent' if gauntlet_style == 'shock' else 'ArmorMain'
        cb.add_limb_loft(la, ha, br_stations, lambda t, b=b_la: {b: 1.0}, br_mat, segs=18, smooth=True)

        rf_v, ff_v, uf_v = frame_from_dir(fa_dir, Vector((0, 0, 1)))
        if rf_v.dot(Vector((sign, 0, 0.5))) < 0:
            rf_v = -rf_v
        cb.add_cylinder_part(
            la + uf_v * (fa_len * 0.78), la + uf_v * (fa_len * 0.84),
            0.050 * ls * g_mult, 0.049 * ls * g_mult, {b_la: 1.0}, 'Glow', segs=18, bevel=0.001
        )

        # Articulated Hand + Fingers + Thumb
        h_dir = (fg - ha).normalized()
        if gauntlet_style == 'shock':
            # Massive stylized electro-brawler fist gauntlets (Spark!)
            f_center = ha.lerp(ht, 0.50)
            cb.add_beveled_box(f_center, (0.125 * ls, 0.135 * ls, 0.135 * ls),
                               (0, sign * math.radians(38), 0), {b_ha: 0.75, b_fg: 0.25}, 'ArmorAccent', bevel=0.016)
            cb.add_beveled_box(f_center + h_dir * 0.055, (0.105 * ls, 0.055 * ls, 0.085 * ls),
                               (0, sign * math.radians(38), 0), {b_fg: 0.7, b_ha: 0.3}, 'WeaponGlow', bevel=0.008)
            cb.add_beveled_box(f_center + Vector((0, -0.058 * ls, 0.01)), (0.095 * ls, 0.032 * ls, 0.042 * ls),
                               (0, sign * math.radians(38), 0), {b_ha: 1.0}, 'MetalTrim', bevel=0.005)
        else:
            cb.add_limb_loft(
                ha, fg,
                [(0.0, 0.038 * ls, 0.025 * ls, 0, 0, 0.30),
                 (0.5, 0.045 * ls, 0.025 * ls, 0, 0, 0.34),
                 (1.0, 0.043 * ls, 0.022 * ls, 0, 0, 0.32)],
                lambda t, b=b_ha: {b: 1.0}, 'ArmorMain', segs=14, smooth=True
            )
            cb.add_limb_loft(
                fg, ht,
                [(0.0, 0.041 * ls, 0.020 * ls, 0, 0, 0.32),
                 (0.55, 0.039 * ls, 0.017 * ls, 0, -0.008, 0.32),
                 (1.0, 0.031 * ls, 0.013 * ls, 0, -0.014, 0.28)],
                lambda t, bh=b_ha, bf=b_fg: {bh: max(0.0, 0.35 - t), bf: min(1.0, 0.65 + t)},
                'MetalTrim', segs=14, smooth=True
            )
            thumb_base = ha.lerp(fg, 0.45) + Vector((-sign * 0.014 * ls, -0.028 * ls, -0.008))
            thumb_tip = thumb_base + h_dir * (0.042 * ls) + Vector((-sign * 0.010, -0.022, -0.012))
            cb.add_cylinder_part(thumb_base, thumb_tip, 0.013 * ls, 0.010 * ls, {b_ha: 0.7, b_fg: 0.3},
                                 'MetalTrim', segs=10, bevel=0.002)


def build_base_legs(cb, j, ls=1.0, heavy_boots=False, power_boots=False):
    """Builds sculpted thighs, knee guards, shin greaves & grounded armored boots (soles strictly at Z=0)."""
    for s, sign in [('L', 1.0), ('R', -1.0)]:
        ul, ll, ft, to = j[f'UpperLeg.{s}'], j[f'LowerLeg.{s}'], j[f'Foot.{s}'], j[f'Toes.{s}']
        b_ul, b_ll, b_ft, b_to = f'UpperLeg.{s}', f'LowerLeg.{s}', f'Foot.{s}', f'Toes.{s}'

        ul_stations = [
            (0.00, 0.090 * ls, 0.096 * ls, 0.0, 0.004, 0.14),
            (0.24, 0.096 * ls, 0.100 * ls, sign * 0.006, -0.006, 0.16),
            (0.58, 0.084 * ls, 0.088 * ls, sign * 0.004, -0.004, 0.16),
            (0.86, 0.066 * ls, 0.070 * ls, 0.0, 0.0, 0.14),
            (1.00, 0.060 * ls, 0.064 * ls, 0.0, 0.0, 0.12),
        ]
        def _ul_w(t, b_ul=b_ul, b_ll=b_ll):
            if t < 0.16:
                k = t / 0.16
                return {'Hips': 0.50 * (1 - k), b_ul: 0.50 + 0.50 * k}
            if t > 0.86:
                k = (t - 0.86) / 0.14
                return {b_ul: 1.0 - 0.35 * k, b_ll: 0.35 * k}
            return {b_ul: 1.0}
        cb.add_limb_loft(ul, ll, ul_stations, _ul_w, 'Undersuit', segs=22, smooth=True)

        # Outer thigh armor plate
        th_mid = ul.lerp(ll, 0.45)
        cb.add_beveled_box(
            (th_mid.x + sign * 0.076 * ls, th_mid.y - 0.008, th_mid.z),
            (0.026 * ls, 0.110 * ls, 0.175), (0, sign * math.radians(-5), 0),
            {b_ul: 1.0}, 'ArmorMain', bevel=0.006, taper_top=(0.9, 1.08), taper_bot=(0.85, 0.86)
        )

        # Sculpted Knee Guard
        cb.add_beveled_box(
            (ll.x, ll.y - 0.072 * ls, ll.z + 0.014),
            (0.092 * ls, 0.044 * ls, 0.115), (math.radians(-6), 0, 0),
            {b_ll: 0.78, b_ul: 0.22}, 'ArmorAccent', bevel=0.009, taper_top=(1.12, 0.8), taper_bot=(0.82, 0.9)
        )
        cb.add_beveled_box(
            (ll.x, ll.y - 0.090 * ls, ll.z + 0.020),
            (0.048 * ls, 0.016 * ls, 0.056), (math.radians(-6), 0, 0),
            {b_ll: 0.78, b_ul: 0.22}, 'MetalTrim', bevel=0.003
        )

        # Lower Leg + Shin Greaves
        ll_stations = [
            (0.00, 0.060 * ls, 0.064 * ls, 0.0, 0.0, 0.12),
            (0.28, 0.068 * ls, 0.074 * ls, 0.0, 0.008, 0.14),
            (0.68, 0.054 * ls, 0.058 * ls, 0.0, 0.002, 0.14),
            (1.00, 0.045 * ls, 0.049 * ls, 0.0, 0.0, 0.12),
        ]
        def _ll_w(t, b_ul=b_ul, b_ll=b_ll, b_ft=b_ft):
            if t < 0.14:
                k = t / 0.14
                return {b_ul: 0.35 * (1 - k), b_ll: 0.65 + 0.35 * k}
            if t > 0.88:
                k = (t - 0.88) / 0.12
                return {b_ll: 1.0 - 0.40 * k, b_ft: 0.40 * k}
            return {b_ll: 1.0}
        cb.add_limb_loft(ll, ft, ll_stations, _ll_w, 'Undersuit', segs=20, smooth=True)

        bm = 1.18 if heavy_boots else (1.10 if power_boots else 1.0)
        greave_stations = [
            (0.14, 0.074 * ls * bm, 0.078 * ls * bm, 0.0, -0.010, 0.26),
            (0.42, 0.074 * ls * bm, 0.078 * ls * bm, 0.0, -0.008, 0.28),
            (0.84, 0.062 * ls * bm, 0.066 * ls * bm, 0.0, -0.006, 0.28),
            (0.96, 0.068 * ls * bm, 0.072 * ls * bm, 0.0, -0.006, 0.28),
        ]
        cb.add_limb_loft(ll, ft, greave_stations, lambda t, b=b_ll: {b: 1.0},
                         'ArmorAccent' if power_boots else 'ArmorMain', segs=18, smooth=True)

        sh_mid = ll.lerp(ft, 0.52)
        cb.add_beveled_box(
            (sh_mid.x, sh_mid.y - 0.068 * ls * bm, sh_mid.z),
            (0.038 * ls, 0.026 * ls, 0.245), (math.radians(-4), 0, 0),
            {b_ll: 1.0}, 'MetalTrim', bevel=0.004, taper_top=(1.15, 0.9), taper_bot=(0.75, 0.85)
        )
        cb.add_beveled_box(
            (sh_mid.x + sign * 0.068 * ls * bm, sh_mid.y - 0.012, sh_mid.z + 0.02),
            (0.010, 0.016, 0.115), (0, 0, 0), {b_ll: 1.0}, 'Glow', bevel=0.002
        )

        # Grounded Armored Boots (sole strictly at Z=0.0..0.020)
        cb.add_beveled_box(
            (ft.x, ft.y - 0.042, 0.052), (0.100 * ls * bm, 0.170 * bm, 0.098),
            (0, 0, 0), {b_ft: 1.0}, 'ArmorMain', bevel=0.009, taper_top=(0.88, 0.85), taper_bot=(1.04, 1.04)
        )
        cb.add_beveled_box(
            (ft.x, ft.y - 0.072, 0.080), (0.082 * ls * bm, 0.108, 0.044),
            (math.radians(24), 0, 0), {b_ft: 0.85, b_to: 0.15}, 'ArmorAccent', bevel=0.007
        )
        cb.add_beveled_box(
            (to.x, to.y - 0.032, 0.032), (0.098 * ls * bm, 0.108 * bm, 0.064),
            (0, 0, 0), {b_to: 0.85, b_ft: 0.15}, 'ArmorMain', bevel=0.008, taper_top=(0.86, 0.78), taper_bot=(1.02, 1.04)
        )
        cb.add_beveled_box(
            (ft.x, ft.y - 0.075, 0.010), (0.106 * ls * bm, 0.258 * bm, 0.020),
            (0, 0, 0), {b_ft: 0.65, b_to: 0.35}, 'Undersuit', bevel=0.003
        )


def build_cape(cb, j, width_top=0.22, width_bot=0.36, tattered=False, mat='Cloth', trim_mat='ArmorAccent'):
    """Builds a sculpted multi-pleated heroic cape bound to Cape_0..4."""
    pts = [j['Cape_0'], j['Cape_1'], j['Cape_2'], j['Cape_3'], j['Cape_4'], j['Cape_End']]
    bone_names = ['Cape_0', 'Cape_1', 'Cape_2', 'Cape_3', 'Cape_4']

    nu, nv = 24, 11
    go, gi, wg = [], [], []

    def eval_chain(u):
        f = u * (len(pts) - 1)
        idx = min(len(pts) - 2, int(f))
        t = f - idx
        p = pts[idx].lerp(pts[idx + 1], t)
        if idx == 0 and t < 0.25:
            w = {'Chest': 0.50 * (1.0 - t / 0.25), 'Cape_0': 0.50 + 0.50 * (t / 0.25)}
        elif idx < len(bone_names) - 1:
            w = {bone_names[idx]: 1.0 - t, bone_names[idx + 1]: t}
        else:
            w = {bone_names[-1]: 1.0}
        return p, w

    for iu in range(nu):
        u = iu / (nu - 1)
        p, w = eval_chain(u)
        p_next, _ = eval_chain(min(1.0, u + 0.03))
        tang = (p_next - p).normalized()
        side = Vector((1.0, 0.0, 0.0))
        norm = tang.cross(side).normalized()
        side = norm.cross(tang).normalized()

        width = width_top + (width_bot - width_top) * (u ** 0.85)
        thick = 0.010 * (1.0 - 0.35 * u)
        ro, ri, rw = [], [], []
        for iv in range(nv):
            v = (iv / (nv - 1)) * 2.0 - 1.0
            pleat = 0.014 * math.cos(v * math.pi * 2.5) * (0.2 + 0.8 * u) - 0.035 * (v * v) * (1.0 - 0.3 * u)
            tatter = 0.0
            if tattered and u > 0.72:
                jag = abs(math.sin(v * math.pi * 3.5))
                tatter = -0.14 * jag * ((u - 0.72) / 0.28)
            base = p + side * (v * width) + norm * pleat + tang * tatter
            ro.append(base + norm * (thick * 0.5))
            ri.append(base - norm * (thick * 0.5))
            rw.append(w)
        go.append(ro)
        gi.append(ri)
        wg.append(rw)

    cb.add_curved_plate(go, gi, wg, mat, smooth=True)
    if not tattered:
        cb.add_curved_plate(go[-3:], gi[-3:], wg[-3:], trim_mat, smooth=True)


def build_scarf(cb, j, mat='Cloth', stripe_mat='Glow'):
    """Builds sleek flowing scarf + neck cowl bound to Scarf_0..4."""
    # Neck cowl
    cowl_stations = [
        (1.39, 0.142, 0.128, 0.004, -0.020),
        (1.42, 0.130, 0.118, 0.006, -0.008),
        (1.45, 0.116, 0.106, 0.008,  0.000),
        (1.48, 0.110, 0.100, 0.008,  0.004),
    ]
    rings_col, rw_col = [], []
    for k, (z, rx, ry, yoff, front_dip) in enumerate(cowl_stations):
        pts = ellipse_ring(rx, ry, segs=24, squircle=0.14)
        ring = []
        for idx_p, (px, py) in enumerate(pts):
            ripple = 0.004 * math.sin(idx_p * 0.9 + k)
            dip = front_dip * max(0.0, -py / max(0.01, ry)) ** 1.4
            ring.append(Vector((px * (1.0 + ripple), py * (1.0 + ripple) + yoff, z + dip)))
        rings_col.append(ring)
        rw_col.append({'Chest': 0.85, 'Neck': 0.15} if k < 2 else {'Chest': 0.55, 'Neck': 0.45})
    cb.add_loft(rings_col, rw_col, mat, cap_start=True, cap_end=True, smooth=True)

    pts = [j['Scarf_0'], j['Scarf_1'], j['Scarf_2'], j['Scarf_3'], j['Scarf_4'], j['Scarf_End']]
    bone_names = ['Scarf_0', 'Scarf_1', 'Scarf_2', 'Scarf_3', 'Scarf_4']
    nu, nv = 24, 7
    go, gi, wg = [], [], []

    def eval_chain(u):
        f = u * (len(pts) - 1)
        idx = min(len(pts) - 2, int(f))
        t = f - idx
        p = pts[idx].lerp(pts[idx + 1], t)
        if idx == 0 and t < 0.2:
            w = {'Chest': 0.45 * (1.0 - t / 0.2), 'Scarf_0': 0.55 + 0.45 * (t / 0.2)}
        elif idx < len(bone_names) - 1:
            w = {bone_names[idx]: 1.0 - t, bone_names[idx + 1]: t}
        else:
            w = {bone_names[-1]: 1.0}
        return p, w

    for iu in range(nu):
        u = iu / (nu - 1)
        p, w = eval_chain(u)
        p_next, _ = eval_chain(min(1.0, u + 0.03))
        tang = (p_next - p).normalized()
        side = Vector((1.0, 0.0, 0.0))
        norm = tang.cross(side).normalized()
        side = norm.cross(tang).normalized()
        width = 0.052 + 0.036 * math.sin(u * math.pi * 0.82)
        if u > 0.78:
            width *= max(0.30, 1.0 - ((u - 0.78) / 0.22) * 0.65)
        thick = 0.008 * (1.0 - 0.4 * u)
        wave_z = 0.018 * math.sin(u * math.pi * 2.5) * u
        ro, ri, rw = [], [], []
        for iv in range(nv):
            v = (iv / (nv - 1)) * 2.0 - 1.0
            base = p + side * (v * width) + norm * wave_z
            ro.append(base + norm * (thick * 0.5))
            ri.append(base - norm * (thick * 0.5))
            rw.append(w)
        go.append(ro)
        gi.append(ri)
        wg.append(rw)

    cb.add_curved_plate(go, gi, wg, mat, smooth=True)
    cb.add_curved_plate(go[18:21], gi[18:21], wg[18:21], stripe_mat, smooth=True)


def build_ribbons(cb, j, mat_l='Glow', mat_r='ArmorAccent'):
    """Builds twin flowing headband/astral ribbons bound to RibbonL_0..3 and RibbonR_0..3."""
    for s, mat in [('L', mat_l), ('R', mat_r)]:
        pts = [j[f'Ribbon{s}_0'], j[f'Ribbon{s}_1'], j[f'Ribbon{s}_2'], j[f'Ribbon{s}_3'], j[f'Ribbon{s}_End']]
        bnames = [f'Ribbon{s}_0', f'Ribbon{s}_1', f'Ribbon{s}_2', f'Ribbon{s}_3']
        nu, nv = 18, 5
        go, gi, wg = [], [], []
        for iu in range(nu):
            u = iu / (nu - 1)
            f = u * (len(pts) - 1)
            idx = min(len(pts) - 2, int(f))
            t = f - idx
            p = pts[idx].lerp(pts[idx + 1], t)
            if idx == 0 and t < 0.25:
                w = {'Head': 0.5 * (1 - t / 0.25), bnames[0]: 0.5 + 0.5 * (t / 0.25)}
            elif idx < len(bnames) - 1:
                w = {bnames[idx]: 1.0 - t, bnames[idx + 1]: t}
            else:
                w = {bnames[-1]: 1.0}
            p_next = pts[min(len(pts) - 1, idx + 1)]
            tang = (p_next - p).normalized() if (p_next - p).length > 1e-4 else Vector((0, 1, -0.3)).normalized()
            side = Vector((1, 0, 0))
            norm = tang.cross(side).normalized()
            side = norm.cross(tang).normalized()
            width = 0.034 * (1.0 - 0.55 * u)
            thick = 0.006
            ro, ri, rw = [], [], []
            for iv in range(nv):
                v = (iv / (nv - 1)) * 2.0 - 1.0
                base = p + side * (v * width)
                ro.append(base + norm * (thick * 0.5))
                ri.append(base - norm * (thick * 0.5))
                rw.append(w)
            go.append(ro)
            gi.append(ri)
            wg.append(rw)
        cb.add_curved_plate(go, gi, wg, mat, smooth=True)


def build_jetpack(cb, j, w=1.0, style='titan'):
    """Builds heavy thruster jetpack (Titan) or twin pressurized fuel tanks (Pyro)."""
    if style == 'pyro':
        # Twin cylindrical pressurized napalm fuel tanks + hoses + manifold
        cb.add_beveled_box((0.0, 0.165 * w, 1.28), (0.26 * w, 0.09, 0.28), (0, 0, 0),
                           {'Chest': 1.0}, 'ArmorMain', bevel=0.010)
        for sign in (-1, 1):
            tx = sign * 0.105 * w
            cb.add_cylinder_part((tx, 0.245 * w, 1.06), (tx, 0.245 * w, 1.44),
                                 0.078, 0.078, {'Chest': 1.0}, 'ArmorAccent', segs=18, bevel=0.012)
            cb.add_sphere_part((tx, 0.245 * w, 1.44), (0.078, 0.078, 0.055), (0, 0, 0), {'Chest': 1.0}, 'MetalTrim', segs=16, rings=10)
            cb.add_sphere_part((tx, 0.245 * w, 1.06), (0.078, 0.078, 0.050), (0, 0, 0), {'Chest': 1.0}, 'MetalTrim', segs=16, rings=10)
            # Glowing fuel gauge band
            cb.add_cylinder_part((tx, 0.245 * w, 1.24), (tx, 0.245 * w, 1.29),
                                 0.082, 0.082, {'Chest': 1.0}, 'Glow', segs=18, bevel=0.002)
            # Nozzle vent at bottom
            cb.add_cylinder_part((tx, 0.245 * w, 0.99), (tx, 0.245 * w, 1.04),
                                 0.044, 0.032, {'Chest': 1.0}, 'Glow', segs=14, bevel=0.002)
    else:
        # Titan heavy armored thruster pack
        cb.add_beveled_box((0.0, 0.215 * w, 1.29), (0.31 * w, 0.17 * w, 0.33), (math.radians(6), 0, 0),
                           {'Chest': 1.0}, 'ArmorMain', bevel=0.014, taper_top=(0.94, 0.88), taper_bot=(0.86, 0.92))
        cb.add_beveled_box((0.0, 0.265 * w, 1.36), (0.20 * w, 0.09 * w, 0.14), (math.radians(8), 0, 0),
                           {'Chest': 1.0}, 'ArmorAccent', bevel=0.008)
        for sign in (-1, 1):
            tx = sign * 0.115 * w
            cb.add_cylinder_part((tx, 0.245 * w, 1.03), (tx, 0.225 * w, 1.15),
                                 0.062, 0.046, {'Chest': 1.0}, 'MetalTrim', segs=16, bevel=0.003)
            cb.add_cylinder_part((tx, 0.248 * w, 1.01), (tx, 0.242 * w, 1.04),
                                 0.052, 0.048, {'Chest': 1.0}, 'Glow', segs=16, bevel=0.001)


def build_wings(cb, j):
    """Builds radiant articulated armored energy wings (Valkyrie) bound to WingL_0/1 & WingR_0/1."""
    # Back wing mount harness
    cb.add_beveled_box((0.0, 0.155, 1.34), (0.22, 0.075, 0.18), (math.radians(8), 0, 0),
                       {'Chest': 1.0}, 'ArmorAccent', bevel=0.008)
    cb.add_crystal_part((0.0, 0.195, 1.34), (0.038, 0.025, 0.065), (0, 0, 0), {'Chest': 1.0}, 'Glow', segs=4)

    for s, sign in [('L', 1.0), ('R', -1.0)]:
        p0 = j[f'Wing{s}_0']
        p1 = j[f'Wing{s}_1']
        p2 = j[f'Wing{s}_End']
        b0, b1 = f'Wing{s}_0', f'Wing{s}_1'

        # Golden armored wing spars
        cb.add_cylinder_part(p0, p1, 0.028, 0.022, {b0: 1.0}, 'ArmorAccent', segs=12, bevel=0.003)
        cb.add_cylinder_part(p1, p2, 0.022, 0.012, {b1: 1.0}, 'ArmorAccent', segs=12, bevel=0.002)
        cb.add_sphere_part(p1, 0.032, (0, 0, 0), {b0: 0.5, b1: 0.5}, 'MetalTrim', segs=12, rings=8)

        # 4 inner armored gold/white feathers + 5 outer blazing cyan plasma blade-feathers!
        for k in range(4):
            t = 0.18 + 0.24 * k
            base = p0.lerp(p1, t)
            f_len = 0.36 + 0.12 * k
            tip = base + Vector((sign * 0.16, 0.10, -f_len))
            mid = base.lerp(tip, 0.5)
            ang_z = sign * math.radians(-18 - k * 4)
            cb.add_beveled_box(mid, (0.078, 0.014, f_len), (math.radians(14), ang_z, 0),
                               {b0: 1.0}, 'ArmorMain' if k % 2 == 0 else 'Glow', bevel=0.003,
                               taper_top=(1.0, 1.0), taper_bot=(0.15, 0.4))

        for k in range(5):
            t = 0.08 + 0.22 * k
            base = p1.lerp(p2, t)
            f_len = 0.56 - 0.065 * k
            tip = base + Vector((sign * (0.18 + 0.05 * k), 0.12, -f_len * 0.85))
            mid = base.lerp(tip, 0.5)
            ang_z = sign * math.radians(-26 - k * 8)
            cb.add_beveled_box(mid, (0.072, 0.012, f_len), (math.radians(16), ang_z, 0),
                               {b1: 1.0}, 'WeaponGlow' if k < 3 else 'Glow', bevel=0.003,
                               taper_top=(1.0, 1.0), taper_bot=(0.10, 0.35))


def build_orbs(cb, j, radius=0.075, style='arcane'):
    """Builds 3 floating energy orbs bound to Orb_0..2 (Arcanus / Chronos)."""
    for i in range(3):
        c = j[f'Orb_{i}']
        b = f'Orb_{i}'
        if style == 'clockwork':
            cb.add_sphere_part(c, radius * 0.72, (0, 0, 0), {b: 1.0}, 'Glow', segs=14, rings=10)
            cb.add_torus_ring(c, radius * 1.15, 0.012, (math.radians(45), math.radians(30 * i), 0), {b: 1.0}, 'ArmorAccent', major_segs=18, minor_segs=8)
        else:
            cb.add_sphere_part(c, radius, (0, 0, 0), {b: 1.0}, 'Glow', segs=14, rings=10)
            cb.add_torus_ring(c, radius * 1.35, 0.011, (math.radians(65), math.radians(45 * i), 0), {b: 1.0}, 'ArmorAccent', major_segs=18, minor_segs=8)
