"""
fighter_anim.py - Fluid, full-body biomechanical 2-bone IK animation engine (30 FPS)
for all Smash fighters. Adapts stances, locomotion, attacks, dual-wielding, and
secondary bone physics (Cape, Scarf, Ribbons, Wings, Halo, Orbiting Orbs, Tassets)
per fighter archetype while guaranteeing zero bone-roll flips and clean Unity FBX baking.

Coordinate space (Blender -> Unity FBX standard):
  Front = -Y, Back = +Y, Left = +X, Right = -X, Up = +Z, Ground = Z=0.
"""
import math
import bpy
from mathutils import Vector, Matrix, Euler


def _clamp01(t):
    return 0.0 if t < 0.0 else (1.0 if t > 1.0 else t)


def _lerp(a, b, t):
    return a + (b - a) * t


def _lerp3(a, b, t):
    return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t)


def _smoothstep(t):
    t = _clamp01(t)
    return t * t * (3.0 - 2.0 * t)


def _smootherstep(t):
    t = _clamp01(t)
    return t * t * t * (t * (t * 6.0 - 15.0) + 10.0)


def _ease_out_cubic(t):
    t = _clamp01(t)
    u = 1.0 - t
    return 1.0 - u * u * u


def _seg_t(t, t0, t1):
    if t1 <= t0:
        return 1.0 if t >= t1 else 0.0
    return _clamp01((t - t0) / (t1 - t0))


def _slerp_dir(d0, d1, t):
    v0 = Vector(d0).normalized()
    v1 = Vector(d1).normalized()
    dot = max(-1.0, min(1.0, v0.dot(v1)))
    if dot > 0.9995:
        return v0.lerp(v1, t).normalized()
    if dot < -0.9995:
        perp = Vector((0.0, 0.0, 1.0)).cross(v0)
        if perp.length < 1e-4:
            perp = Vector((1.0, 0.0, 0.0)).cross(v0)
        perp.normalize()
        ang = math.pi * t
        return (v0 * math.cos(ang) + perp * math.sin(ang)).normalized()
    theta = math.acos(dot)
    st = math.sin(theta)
    return (v0 * (math.sin((1.0 - t) * theta) / st) + v1 * (math.sin(t * theta) / st)).normalized()


def _arc_pos(pivot, radius, ang_rad, plane='horiz', tilt_z=0.0):
    px, py, pz = pivot
    ca, sa = math.cos(ang_rad), math.sin(ang_rad)
    if plane == 'horiz':
        return (px + radius * sa, py - radius * ca, pz + tilt_z * sa)
    elif plane == 'vert_front':
        return (px + tilt_z * sa, py - radius * ca, pz + radius * sa)
    return (px + radius * sa, py - radius * ca, pz)


def _rot_xyz_deg(px=0.0, py=0.0, pz=0.0):
    return Euler((math.radians(px), math.radians(py), math.radians(pz)), 'XYZ').to_matrix()


def _basis_from_y_and_z(y_dir, z_hint):
    y = y_dir.normalized()
    z = z_hint - y * z_hint.dot(y)
    if z.length < 1e-5:
        alt = Vector((1.0, 0.0, 0.0)) if abs(y.x) < 0.8 else Vector((0.0, 0.0, 1.0))
        z = alt - y * alt.dot(y)
    z.normalize()
    x = y.cross(z).normalized()
    z = x.cross(y).normalized()
    return Matrix(((x.x, y.x, z.x), (x.y, y.y, z.y), (x.z, y.z, z.z)))


def _solve_2bone_ik(root_pos, target_pos, len1, len2, pole_dir):
    to_tgt = target_pos - root_pos
    dist = to_tgt.length
    min_d = abs(len1 - len2) + 0.014
    max_d = (len1 + len2) - 0.014
    clamped = max(min_d, min(max_d, dist))
    fwd = Vector((0.0, -1.0, 0.0)) if dist < 1e-5 else (to_tgt / dist)

    cos_a = (len1 * len1 + clamped * clamped - len2 * len2) / (2.0 * len1 * clamped)
    cos_a = max(-1.0, min(1.0, cos_a))
    sin_a = math.sqrt(max(0.0, 1.0 - cos_a * cos_a))

    bend_dir = pole_dir - fwd * pole_dir.dot(fwd)
    if bend_dir.length < 1e-4:
        alt = Vector((0.0, -1.0, 0.0)) if abs(fwd.y) < 0.8 else Vector((1.0, 0.0, 0.0))
        bend_dir = alt - fwd * alt.dot(fwd)
    bend_dir.normalize()

    mid_pos = root_pos + fwd * (len1 * cos_a) + bend_dir * (len1 * sin_a)
    end_pos = root_pos + fwd * clamped
    return mid_pos, end_pos, bend_dir


class PoseSolver:
    def __init__(self, arm_obj):
        self.arm = arm_obj
        self.bones = set(b.name for b in arm_obj.data.bones)
        self.rest_mat = {}
        self.rest_len = {}
        self.parent_name = {}
        for b in arm_obj.data.bones:
            self.rest_mat[b.name] = b.matrix_local.copy()
            self.rest_len[b.name] = (b.tail_local - b.head_local).length
            self.parent_name[b.name] = b.parent.name if b.parent else None

        self.pose_world = {}
        self.prev_quats = {}
        self.prev_world_rot = {}
        for pb in arm_obj.pose.bones:
            pb.rotation_mode = 'QUATERNION'

    def reset_continuity(self):
        self.prev_quats.clear()
        self.prev_world_rot.clear()

    def begin_pose(self):
        self.pose_world.clear()
        for pb in self.arm.pose.bones:
            pb.location = Vector((0.0, 0.0, 0.0))
            pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
            pb.scale = Vector((1.0, 1.0, 1.0))
        self.pose_world['Root'] = self.rest_mat['Root'].copy()

    def _get_parent_world(self, bname):
        p = self.parent_name[bname]
        if p is None:
            return Matrix.Identity(4)
        if p not in self.pose_world:
            self.pose_world[p] = self.rest_mat[p].copy()
        return self.pose_world[p]

    def _rest_local(self, bname):
        p = self.parent_name[bname]
        if p is None:
            return self.rest_mat[bname].copy()
        return self.rest_mat[p].inverted() @ self.rest_mat[bname]

    def _apply_world_rot(self, bname, desired_world_rot3, world_head_offset=None):
        if bname not in self.bones:
            return None
        pb = self.arm.pose.bones[bname]
        p_world = self._get_parent_world(bname)
        m_rl = self._rest_local(bname)
        base_world = p_world @ m_rl

        local_rot3 = base_world.to_3x3().inverted() @ desired_world_rot3
        q = local_rot3.to_quaternion().normalized()
        if bname in self.prev_quats and q.dot(self.prev_quats[bname]) < 0.0:
            q.negate()
        pb.rotation_quaternion = q

        loc_basis = Vector((0.0, 0.0, 0.0))
        if world_head_offset is not None:
            loc_basis = base_world.to_3x3().inverted() @ Vector(world_head_offset)
            pb.location = loc_basis

        m_basis = Matrix.Translation(loc_basis) @ q.to_matrix().to_4x4()
        self.pose_world[bname] = base_world @ m_basis
        return self.pose_world[bname]

    def _basis_smooth_twist(self, bname, y_dir, fallback_z_hint):
        y = y_dir.normalized()
        if bname in self.prev_world_rot:
            prev_z = self.prev_world_rot[bname].col[2].copy()
            z_pt = prev_z - y * prev_z.dot(y)
            if z_pt.length > 1e-4:
                z_pt.normalize()
                zh = fallback_z_hint - y * fallback_z_hint.dot(y)
                if zh.length > 0.15:
                    zh.normalize()
                    if zh.dot(z_pt) > 0.35:
                        z_pt = z_pt.lerp(zh, 0.18).normalized()
                return _basis_from_y_and_z(y, z_pt)
        return _basis_from_y_and_z(y, fallback_z_hint)

    def set_bone_delta_world(self, bname, px=0.0, py=0.0, pz=0.0, world_offset=None):
        if bname not in self.bones:
            return None
        p_world = self._get_parent_world(bname)
        m_rl = self._rest_local(bname)
        base_world = p_world @ m_rl
        rot_delta = _rot_xyz_deg(px, py, pz)
        desired_rot3 = rot_delta @ base_world.to_3x3()
        return self._apply_world_rot(bname, desired_rot3, world_head_offset=world_offset)

    def set_root_transform(self, pos=(0, 0, 0), rot=(0, 0, 0)):
        r3 = _rot_xyz_deg(*rot) @ self.rest_mat['Root'].to_3x3()
        self._apply_world_rot('Root', r3, world_head_offset=pos)

    def set_spine(self, hips_offset=(0, 0, 0), hips_rot=(0, 0, 0),
                  spine_rot=(0, 0, 0), chest_rot=(0, 0, 0),
                  neck_rot=(0, 0, 0), head_rot=(0, 0, 0)):
        self.set_bone_delta_world('Hips', *hips_rot, world_offset=hips_offset)
        self.set_bone_delta_world('Spine', *spine_rot)
        self.set_bone_delta_world('Chest', *chest_rot)
        self.set_bone_delta_world('Neck', *neck_rot)
        self.set_bone_delta_world('Head', *head_rot)

    def set_leg_ik(self, side, foot_pos, knee_pole=None, foot_pitch=0.0, foot_yaw=0.0,
                   foot_roll=0.0, toe_pitch=0.0):
        b_ul, b_ll, b_ft, b_to = f'UpperLeg.{side}', f'LowerLeg.{side}', f'Foot.{side}', f'Toes.{side}'
        sign = 1.0 if side == 'L' else -1.0

        hips_w = self.pose_world['Hips']
        hip_head = (hips_w @ self._rest_local(b_ul)).translation
        l1 = self.rest_len[b_ul]
        l2 = self.rest_len[b_ll]

        knee_pole = Vector((sign * 0.22, -1.0, 0.18) if knee_pole is None else knee_pole).normalized()
        knee_pos, ankle_pos, bend_dir = _solve_2bone_ik(hip_head, Vector(foot_pos), l1, l2, knee_pole)

        self._apply_world_rot(b_ul, self._basis_smooth_twist(b_ul, knee_pos - hip_head, bend_dir))
        self._apply_world_rot(b_ll, self._basis_smooth_twist(b_ll, ankle_pos - knee_pos, bend_dir))

        ft_rot = _rot_xyz_deg(foot_pitch, foot_roll, foot_yaw) @ self.rest_mat[b_ft].to_3x3()
        self._apply_world_rot(b_ft, ft_rot)
        self.set_bone_delta_world(b_to, px=toe_pitch)
        return hip_head, knee_pos, ankle_pos

    def set_arm_ik(self, side, hand_pos, elbow_pole=None, shoulder_rot=(0, 0, 0),
                   hand_dir=None, hand_up=None, finger_curl=55.0, weapon_dir=None):
        b_sh, b_ua, b_la, b_ha, b_fg = (
            f'Shoulder.{side}', f'UpperArm.{side}', f'LowerArm.{side}', f'Hand.{side}', f'Fingers.{side}'
        )
        sign = 1.0 if side == 'L' else -1.0

        self.set_bone_delta_world(b_sh, *shoulder_rot)
        sh_w = self.pose_world[b_sh]
        ua_head = (sh_w @ self._rest_local(b_ua)).translation
        l1 = self.rest_len[b_ua]
        l2 = self.rest_len[b_la]

        elbow_pole = Vector((sign * 0.48, 0.52, -0.70) if elbow_pole is None else elbow_pole).normalized()
        elbow_pos, wrist_pos, bend_dir = _solve_2bone_ik(ua_head, Vector(hand_pos), l1, l2, elbow_pole)

        ua_dir = (elbow_pos - ua_head).normalized()
        la_dir = (wrist_pos - elbow_pos).normalized()

        # STRICT ANATOMICAL ELBOW HINGE PLANE:
        # Both UpperArm (+Z = inner bicep/elbow crease) and LowerArm (+Z = inner forearm/palm side)
        # MUST lie in the exact same bend plane pointing cleanly into the bend (-bend_dir).
        # Zero counter-twist, zero S-curve pretzels, zero shoulder flip!
        hinge = ua_dir.cross(la_dir)
        if hinge.length < 1e-3:
            hinge = ua_dir.cross(bend_dir)
        if hinge.length < 1e-4:
            hinge = Vector((0.0, 0.0, 1.0)).cross(ua_dir)
        hinge.normalize()

        # Ensure inner-elbow +Z always faces INTO the bend (-bend_dir)
        ua_z = hinge.cross(ua_dir).normalized()
        if ua_z.dot(-bend_dir) < 0.0:
            hinge = -hinge
            ua_z = -ua_z
        la_z = hinge.cross(la_dir).normalized()

        # Gentle anatomical upper-arm external rotation when elbow is relaxed near straight
        bend_cos = max(-1.0, min(1.0, ua_dir.dot(la_dir)))
        bend_amt = math.sqrt(max(0.0, 1.0 - bend_cos * bend_cos))
        if bend_amt < 0.25:
            chest_fwd = self.pose_world['Chest'].to_3x3().col[2].normalized() if 'Chest' in self.pose_world else Vector((0, -1, 0))
            blend_k = (0.25 - bend_amt) / 0.25 * 0.35
            ua_z = ua_z.lerp(chest_fwd, blend_k).normalized()
            la_z = la_z.lerp(chest_fwd, blend_k).normalized()

        self._apply_world_rot(b_ua, _basis_from_y_and_z(ua_dir, ua_z))
        self._apply_world_rot(b_la, _basis_from_y_and_z(la_dir, la_z))

        # Anatomical wrist orientation: stays aligned with forearm (zero 180-deg broken wrists!).
        # When gripping a weapon shaft (weapon_dir), pronate/supinate naturally so the shaft passes
        # across the closed palm crease (local X axis of Hand = shaft axis)!
        if hand_dir is not None:
            hu = Vector(hand_up) if hand_up is not None else la_z
            self._apply_world_rot(b_ha, _basis_from_y_and_z(Vector(hand_dir), hu))
        elif weapon_dir is not None:
            w_axis = Vector(weapon_dir).normalized()
            # Keep Hand pointing mostly along forearm while rotating wrist roll so palm wraps shaft!
            # Desired palm normal (+Z) is orthogonal to both forearm (la_dir) and shaft (w_axis).
            palm_n = la_dir.cross(w_axis)
            if palm_n.length > 0.15:
                palm_n.normalize()
                # Choose sign closest to forearm inner surface (la_z) so wrist never twists past +/-90 deg!
                if palm_n.dot(la_z) < 0.0:
                    palm_n = -palm_n
                # Blend softly (70% grip alignment, 30% forearm comfort) to keep forearm/wrist organic
                ha_z = la_z.lerp(palm_n, 0.72).normalized()
                # Gentle ulnar/radial tilt toward perpendicular to shaft (clamped to <= 22 deg!)
                perp_y = la_dir - w_axis * la_dir.dot(w_axis)
                if perp_y.length > 0.25:
                    perp_y.normalize()
                    ha_y = la_dir.lerp(perp_y, 0.35).normalized()
                else:
                    ha_y = la_dir
                self._apply_world_rot(b_ha, _basis_from_y_and_z(ha_y, ha_z))
            else:
                self._apply_world_rot(b_ha, _basis_from_y_and_z(la_dir, la_z))
        else:
            self._apply_world_rot(b_ha, _basis_from_y_and_z(la_dir, la_z))

        # Pure anatomical finger flexion around local +X (curls +Y fingers cleanly INWARD toward +Z palm!)
        # Zero sideways Z-bending!
        pb_fg = self.arm.pose.bones[b_fg]
        q_fg = Euler((math.radians(finger_curl), 0.0, 0.0), 'XYZ').to_quaternion().normalized()
        if b_fg in self.prev_quats and q_fg.dot(self.prev_quats[b_fg]) < 0.0:
            q_fg.negate()
        pb_fg.rotation_quaternion = q_fg
        self.pose_world[b_fg] = self.pose_world[b_ha] @ self._rest_local(b_fg) @ q_fg.to_matrix().to_4x4()
        return wrist_pos

    def aim_weapon(self, bname, blade_dir, edge_dir=None):
        if bname not in self.bones:
            return
        y = Vector(blade_dir).normalized()
        if edge_dir is None:
            edge_dir = Vector((0.0, -1.0, 0.0))
        spine_dir = -Vector(edge_dir).normalized()
        self._apply_world_rot(bname, self._basis_smooth_twist(bname, y, spine_dir))

    def animate_secondary(self, elev_z=-0.35, wind_x=0.12, wave_amp=0.16, phase=0.0,
                          tasset_flare=14.0, wing_flap=0.0, wing_sweep=0.0, orb_phase=0.0):
        # Scarf
        if 'Scarf_0' in self.bones:
            for i in range(5):
                t = i / 4.0
                wz = elev_z + wave_amp * math.sin(phase - i * 0.90) * (0.45 + 0.55 * t)
                wx = wind_x * (0.5 + 0.7 * t) + (wave_amp * 0.45) * math.cos(phase * 0.85 - i * 1.05) * t
                wy = max(0.65, 1.0 - 0.15 * abs(wz))
                dir_v = Vector((wx, wy, wz)).normalized()
                up_v = Vector((0.20 * math.sin(phase * 0.7 - i * 0.7), -0.15, 1.0)).normalized()
                self._apply_world_rot(f'Scarf_{i}', _basis_from_y_and_z(dir_v, up_v))

        # Cape
        if 'Cape_0' in self.bones:
            for i in range(5):
                t = i / 4.0
                billow = max(0.0, elev_z + 0.45) * 0.65
                wy = 0.25 + billow * (0.35 + 0.65 * t) + wave_amp * 0.45 * math.sin(phase - i * 0.85) * t
                wz = -1.0 + billow * 0.45 + wave_amp * 0.35 * math.cos(phase - i * 0.85) * t
                wx = wind_x * 0.6 * t
                dir_v = Vector((wx, wy, wz)).normalized()
                self._apply_world_rot(f'Cape_{i}', _basis_from_y_and_z(dir_v, Vector((0.0, 1.0, 0.25))))

        # Ribbons
        if 'RibbonL_0' in self.bones:
            for s, sign in [('L', 1.0), ('R', -1.0)]:
                for i in range(4):
                    t = i / 3.0
                    ph = phase + (0.0 if s == 'L' else 1.4)
                    wz = elev_z * 0.8 + wave_amp * math.sin(ph - i * 0.95) * (0.4 + 0.6 * t)
                    wx = sign * 0.22 + wind_x * 0.6 * t + 0.12 * math.cos(ph - i) * t
                    dir_v = Vector((wx, 0.92, wz)).normalized()
                    self._apply_world_rot(f'Ribbon{s}_{i}', _basis_from_y_and_z(dir_v, Vector((0, 0, 1))))

        # Articulated Wings (Valkyrie)
        if 'WingL_0' in self.bones:
            for s, sign in [('L', 1.0), ('R', -1.0)]:
                self.set_bone_delta_world(f'Wing{s}_0', px=wing_sweep * 0.4, py=sign * wing_flap, pz=-sign * wing_sweep)
                self.set_bone_delta_world(f'Wing{s}_1', px=wing_sweep * 0.3, py=sign * (wing_flap * 0.8), pz=-sign * (wing_sweep * 0.6))

        # Spinning Halo (Arcanus / Chronos)
        if 'Halo' in self.bones:
            # Smoothly rotate Halo around its face/vertical axis!
            self.set_bone_delta_world('Halo', px=0.0, py=math.degrees(orb_phase) * 0.5, pz=math.degrees(orb_phase) * 0.25)

        # Orbiting Orbs (Arcanus / Chronos)
        if 'Orb_0' in self.bones:
            for i in range(3):
                a = orb_phase + i * (2.0 * math.pi / 3.0)
                ox = 0.06 * math.cos(a)
                oy = 0.06 * math.sin(a)
                oz = 0.09 * math.sin(a * 1.5)
                self.set_bone_delta_world(f'Orb_{i}', px=math.degrees(a) * 0.3, py=0.0, pz=math.degrees(a), world_offset=(ox, oy, oz))

        # Tassets
        if 'Tasset_F' in self.bones:
            self.set_bone_delta_world('Tasset_F', px=-tasset_flare * 1.30)
            self.set_bone_delta_world('Tasset_B', px=tasset_flare * 1.10)
            self.set_bone_delta_world('Tasset_L', py=tasset_flare * 1.10)
            self.set_bone_delta_world('Tasset_R', py=-tasset_flare * 1.10)

    def insert_keyframe(self, frame):
        for pb in self.arm.pose.bones:
            self.prev_quats[pb.name] = pb.rotation_quaternion.copy()
            if pb.name in self.pose_world:
                self.prev_world_rot[pb.name] = self.pose_world[pb.name].to_3x3().copy()
            pb.keyframe_insert(data_path='rotation_quaternion', frame=frame)
            if pb.name in ('Root', 'Hips', 'Orb_0', 'Orb_1', 'Orb_2'):
                pb.keyframe_insert(data_path='location', frame=frame)


# ==============================================================================
# Style-Specific Canonical Idle Presets
# ==============================================================================

def _make_idle_base(style, w=1.0):
    base = dict(
        hips_off=(0.0, 0.02, -0.095),
        hips_rot=(8.0, 0.0, -24.0),
        spine_rot=(8.0, 0.0, -4.0),
        chest_rot=(6.0, 0.0, 8.0),
        neck_rot=(-8.0, 0.0, 8.0),
        head_rot=(-8.0, 0.0, 12.0),
        foot_l=(0.16 * w, -0.22, 0.105),
        foot_r=(-0.21 * w, 0.24, 0.105),
        hand_r=(-0.26 * w, -0.22, 1.02),
        elbow_r=(-0.85, 0.55, -0.45),
        blade_dir=(0.28, -0.86, 0.42),
        edge_dir=(0.15, -0.35, -0.92),
        blade_l_dir=(-0.22, -0.84, 0.48),
        edge_l_dir=(-0.15, -0.35, -0.92),
        hand_l=(0.16 * w, -0.34, 1.16),
        elbow_l=(0.85, 0.45, -0.55),
        wing_flap=8.0, wing_sweep=14.0,
    )

    if style == 'hammer':
        # Heavy powerhouse stance, jet-hammer resting naturally over right shoulder (relaxed downward elbow!)
        base.update(
            hips_off=(0.0, 0.02, -0.09),
            hips_rot=(6.0, 0.0, -18.0),
            chest_rot=(6.0, 0.0, 6.0),
            foot_l=(0.20 * w, -0.22, 0.105),
            foot_r=(-0.22 * w, 0.22, 0.105),
            hand_r=(-0.34 * w, -0.14, 1.30),
            elbow_r=(-0.52, 0.35, -0.78),
            blade_dir=(0.16, 0.68, 0.72),
            edge_dir=(0.0, -0.72, 0.68),
            hand_l=(0.28 * w, -0.26, 1.08),
            elbow_l=(0.55, 0.45, -0.70),
        )
    elif style == 'brawler':
        # Energetic boxer guard: both electro-gauntlet fists raised!
        base.update(
            hips_off=(0.0, 0.01, -0.125),
            hips_rot=(10.0, 0.0, -28.0),
            chest_rot=(12.0, 0.0, 12.0),
            head_rot=(-10.0, 0.0, 14.0),
            hand_r=(-0.16 * w, -0.28, 1.24),
            elbow_r=(-0.55, 0.40, -0.80),
            hand_l=(0.14 * w, -0.38, 1.30),
            elbow_l=(0.55, 0.35, -0.80),
            blade_dir=(0.0, -1.0, 0.1),
            blade_l_dir=(0.0, -1.0, 0.1),
        )
    elif style == 'staff':
        # Regal technomage stance: tall staff held upright-angled, left hand channeling arcane power
        base.update(
            hips_off=(0.0, 0.01, -0.06),
            hips_rot=(4.0, 0.0, -18.0),
            spine_rot=(4.0, 0.0, -2.0),
            chest_rot=(4.0, 0.0, 6.0),
            hand_r=(-0.30 * w, -0.22, 1.06),
            blade_dir=(0.12, -0.24, 0.96),
            edge_dir=(0.0, -0.96, -0.24),
            hand_l=(0.22 * w, -0.34, 1.24),
            elbow_l=(0.85, 0.35, -0.55),
        )
    elif style == 'scythe':
        # Menacing reaper crouch guard: long scythe angled diagonally forward-up
        base.update(
            hips_off=(0.0, 0.02, -0.11),
            hips_rot=(10.0, 0.0, -30.0),
            chest_rot=(10.0, 0.0, 10.0),
            hand_r=(-0.28 * w, -0.16, 1.00),
            blade_dir=(0.34, -0.68, 0.65),
            edge_dir=(0.10, -0.68, -0.72),
            hand_l=(0.16 * w, -0.34, 1.14),
        )
    elif style == 'spear':
        # Proud winged paladin spear guard, spear aimed straight forward
        base.update(
            hips_off=(0.0, 0.01, -0.08),
            hips_rot=(6.0, 0.0, -24.0),
            chest_rot=(6.0, 0.0, 8.0),
            hand_r=(-0.28 * w, -0.14, 1.06),
            blade_dir=(0.14, -0.96, 0.24),
            edge_dir=(0.0, -0.24, -0.96),
            hand_l=(0.14 * w, -0.36, 1.22),
            wing_flap=10.0, wing_sweep=16.0,
        )
    elif style == 'cannon':
        # Heavy demolitionist hip-braced FlameCannon stance!
        base.update(
            hips_off=(0.0, 0.02, -0.10),
            hips_rot=(8.0, 0.0, -22.0),
            chest_rot=(8.0, 0.0, 6.0),
            hand_r=(-0.28 * w, -0.20, 1.00),
            elbow_r=(-0.82, 0.55, -0.50),
            blade_dir=(0.12, -0.98, 0.14),
            edge_dir=(0.0, -0.14, -0.98),
            hand_l=(0.08 * w, -0.40, 1.06),
            elbow_l=(0.70, 0.35, -0.65),
        )
    elif style == 'halberd':
        # Regal Frost Knight guard: tall crystalline halberd angled majestically
        base.update(
            hips_off=(0.0, 0.02, -0.075),
            hips_rot=(6.0, 0.0, -20.0),
            chest_rot=(5.0, 0.0, 6.0),
            hand_r=(-0.28 * w, -0.20, 1.08),
            blade_dir=(0.24, -0.56, 0.79),
            edge_dir=(0.0, -0.80, -0.60),
            hand_l=(0.14 * w, -0.34, 1.18),
        )
    elif style == 'rifle':
        # Tactical sniper stance: two-handed RailRifle aimed forward!
        base.update(
            hips_off=(0.0, 0.02, -0.105),
            hips_rot=(8.0, 0.0, -34.0),
            chest_rot=(8.0, 0.0, 10.0),
            head_rot=(-6.0, 0.0, 22.0),
            hand_r=(-0.22 * w, -0.18, 1.16),
            elbow_r=(-0.85, 0.45, -0.50),
            blade_dir=(0.14, -0.98, 0.08),
            edge_dir=(0.0, -0.08, -0.99),
            hand_l=(0.06 * w, -0.44, 1.20),
            elbow_l=(0.65, 0.30, -0.75),
        )
    elif style == 'dual_blades':
        # Agile dual-blade Chronos assassin guard!
        base.update(
            hips_off=(0.0, 0.01, -0.115),
            hips_rot=(9.0, 0.0, -24.0),
            chest_rot=(10.0, 0.0, 8.0),
            hand_r=(-0.28 * w, -0.24, 1.06),
            blade_dir=(0.26, -0.86, 0.44),
            edge_dir=(0.15, -0.35, -0.92),
            hand_l=(0.26 * w, -0.34, 1.18),
            blade_l_dir=(-0.30, -0.82, 0.48),
            edge_l_dir=(-0.15, -0.35, -0.92),
        )
    elif style == 'dual_axes':
        # Hunched ferocious Berserk twin-axe stance!
        base.update(
            hips_off=(0.0, 0.01, -0.14),
            hips_rot=(14.0, 0.0, -18.0),
            spine_rot=(10.0, 0.0, -2.0),
            chest_rot=(12.0, 0.0, 6.0),
            head_rot=(-14.0, 0.0, 10.0),
            foot_l=(0.20 * w, -0.24, 0.105),
            foot_r=(-0.22 * w, 0.24, 0.105),
            hand_r=(-0.34 * w, -0.26, 1.00),
            elbow_r=(-0.88, 0.55, -0.35),
            blade_dir=(0.22, -0.84, 0.48),
            edge_dir=(0.0, -0.48, -0.88),
            hand_l=(0.34 * w, -0.30, 1.04),
            elbow_l=(0.88, 0.55, -0.35),
            blade_l_dir=(-0.22, -0.84, 0.48),
            edge_l_dir=(0.0, -0.48, -0.88),
        )
    return base


def _apply_pose_dict(s, d):
    s.set_spine(
        hips_offset=d['hips_off'],
        hips_rot=d['hips_rot'],
        spine_rot=d['spine_rot'],
        chest_rot=d['chest_rot'],
        neck_rot=d['neck_rot'],
        head_rot=d['head_rot'],
    )
    s.set_leg_ik('L', d['foot_l'],
                 knee_pole=d.get('knee_l', (0.24, -1.0, 0.16)),
                 foot_pitch=d.get('fp_l', 0.0),
                 foot_yaw=d.get('fy_l', 14.0),
                 toe_pitch=d.get('tp_l', 0.0))
    s.set_leg_ik('R', d['foot_r'],
                 knee_pole=d.get('knee_r', (-0.42, -0.86, 0.16)),
                 foot_pitch=d.get('fp_r', 0.0),
                 foot_yaw=d.get('fy_r', -34.0),
                 toe_pitch=d.get('tp_r', 0.0))
    s.set_arm_ik('R', d['hand_r'],
                 elbow_pole=d.get('elbow_r', (-0.55, 0.48, -0.68)),
                 shoulder_rot=d.get('sh_r', (0, 0, 0)),
                 finger_curl=d.get('curl_r', 82.0),
                 weapon_dir=d.get('blade_dir'))
    s.aim_weapon('Weapon_R', d['blade_dir'], d['edge_dir'])
    s.set_arm_ik('L', d['hand_l'],
                 elbow_pole=d.get('elbow_l', (0.55, 0.48, -0.68)),
                 shoulder_rot=d.get('sh_l', (0, 0, 0)),
                 finger_curl=d.get('curl_l', 55.0),
                 weapon_dir=d.get('blade_l_dir') if 'Weapon_L' in s.bones else None)
    if 'Weapon_L' in s.bones:
        s.aim_weapon('Weapon_L', d.get('blade_l_dir', (-0.25, -0.82, 0.45)), d.get('edge_l_dir', (-0.15, -0.35, -0.92)))

    s.animate_secondary(
        elev_z=d.get('scarf_z', -0.35),
        wind_x=d.get('scarf_x', 0.14),
        wave_amp=d.get('scarf_amp', 0.14),
        phase=d.get('scarf_ph', 0.0),
        tasset_flare=d.get('tasset', 14.0),
        wing_flap=d.get('wing_flap', 10.0),
        wing_sweep=d.get('wing_sweep', 14.0),
        orb_phase=d.get('orb_ph', d.get('scarf_ph', 0.0) * 0.5),
    )


def _blend_pose(a, b, t, idle_ref):
    out = {}
    for k in ('hips_off', 'hips_rot', 'spine_rot', 'chest_rot', 'neck_rot', 'head_rot',
              'foot_l', 'foot_r', 'hand_r', 'hand_l', 'elbow_r', 'elbow_l',
              'knee_l', 'knee_r', 'sh_r', 'sh_l'):
        va = a.get(k, idle_ref.get(k, (0.0, 0.0, 0.0)))
        vb = b.get(k, idle_ref.get(k, (0.0, 0.0, 0.0)))
        out[k] = _lerp3(va, vb, t)
    defaults = {'fy_l': 14.0, 'fy_r': -34.0, 'curl_r': 82.0, 'curl_l': 55.0,
                'tasset': 14.0, 'wing_flap': 10.0, 'wing_sweep': 14.0}
    for k in ('fp_l', 'fy_l', 'tp_l', 'fp_r', 'fy_r', 'tp_r',
              'curl_r', 'curl_l', 'scarf_z', 'scarf_x', 'scarf_amp', 'scarf_ph',
              'tasset', 'wing_flap', 'wing_sweep', 'orb_ph'):
        va = a.get(k, defaults.get(k, 0.0))
        vb = b.get(k, va)
        out[k] = _lerp(va, vb, t)
    out['blade_dir'] = tuple(_slerp_dir(a.get('blade_dir', idle_ref['blade_dir']), b.get('blade_dir', idle_ref['blade_dir']), t))
    out['edge_dir'] = tuple(_slerp_dir(a.get('edge_dir', idle_ref['edge_dir']), b.get('edge_dir', idle_ref['edge_dir']), t))
    out['blade_l_dir'] = tuple(_slerp_dir(a.get('blade_l_dir', idle_ref['blade_l_dir']), b.get('blade_l_dir', idle_ref['blade_l_dir']), t))
    out['edge_l_dir'] = tuple(_slerp_dir(a.get('edge_l_dir', idle_ref['edge_l_dir']), b.get('edge_l_dir', idle_ref['edge_l_dir']), t))
    return out


# ==============================================================================
# 14 Fluid Dense-Sampled Combat & Locomotion Animations (Parametrized by Style!)
# ==============================================================================

def build_all_animations(arm_obj, prefix, style='scythe', w=1.0):
    bpy.context.scene.render.fps = 30
    IDLE = _make_idle_base(style, w)
    dual = style in ('dual_blades', 'dual_axes')
    ranged = style in ('rifle', 'cannon', 'staff')
    heavy = style in ('hammer', 'halberd', 'dual_axes')

    def eval_idle(s, u):
        ph = 2.0 * math.pi * u
        b = math.sin(ph)
        b_lag = math.sin(ph - 0.65)
        sway = math.cos(ph)
        bounce = math.sin(ph * 2.0) if style in ('brawler', 'dual_axes', 'dual_blades') else b

        d = dict(IDLE)
        ho = IDLE['hips_off']
        d['hips_off'] = (ho[0] + 0.008 * sway, ho[1] + 0.006 * b, ho[2] + (0.022 if style == 'brawler' else 0.015) * bounce)
        hr = IDLE['hips_rot']
        d['hips_rot'] = (hr[0] - 1.2 * b, 1.2 * sway, hr[2] + 1.5 * sway)
        cr = IDLE['chest_rot']
        d['chest_rot'] = (cr[0] + 2.4 * b, -1.0 * sway, cr[2] - 1.5 * sway)
        p_r = IDLE['hand_r']
        d['hand_r'] = (p_r[0] + 0.010 * sway, p_r[1] + 0.010 * b_lag, p_r[2] + 0.022 * bounce)
        p_l = IDLE['hand_l']
        d['hand_l'] = (p_l[0] - 0.010 * sway, p_l[1] - 0.010 * b_lag, p_l[2] + 0.020 * (-bounce if style == 'brawler' else b_lag))
        d['scarf_z'] = -0.38 + 0.06 * b
        d['scarf_x'] = 0.14 + 0.06 * sway
        d['scarf_amp'] = 0.14
        d['scarf_ph'] = ph * 2.0
        d['wing_flap'] = 10.0 + 7.5 * b
        d['wing_sweep'] = 14.0 + 4.0 * sway
        d['orb_ph'] = ph
        _apply_pose_dict(s, d)

    def eval_run(s, u):
        ph = 2.0 * math.pi * u
        bounce = math.cos(4.0 * math.pi * (u - 0.40))
        stride_cos = math.cos(ph)
        lean = 18.0 if heavy else (28.0 if style in ('brawler', 'dual_blades', 'scythe') else 22.0)

        s.set_spine(
            hips_offset=(0.018 * stride_cos, -0.04 + 0.024 * bounce, -0.140 + 0.050 * bounce),
            hips_rot=(lean + 2.5 * bounce, -4.0 * stride_cos, -13.0 * stride_cos),
            spine_rot=(10.0, 2.2 * stride_cos, 6.0 * stride_cos),
            chest_rot=(9.0 - 2.0 * bounce, 3.0 * stride_cos, 15.0 * stride_cos),
            neck_rot=(-lean * 0.65, -1.2 * stride_cos, -4.0 * stride_cos),
            head_rot=(-lean * 0.85 + 1.5 * bounce, 0.0, -6.0 * stride_cos),
        )

        stride_len = 0.34 if heavy else 0.42
        def run_leg(side, phase_u):
            p = phase_u % 1.0
            sign = 1.0 if side == 'L' else -1.0
            stance_end = 0.46
            if p <= stance_end:
                st = p / stance_end
                fy = _lerp(-stride_len, stride_len + 0.04, st)
                if st < 0.72:
                    fz, fp, tp = 0.105, _lerp(-14.0, 2.0, st / 0.72), 0.0
                else:
                    k = _smoothstep((st - 0.72) / 0.28)
                    fz, fp, tp = _lerp(0.105, 0.155, k), _lerp(2.0, 34.0, k), _lerp(0.0, -30.0, k)
            else:
                sw = (p - stance_end) / (1.0 - stance_end)
                fy = _lerp(stride_len + 0.04, -stride_len, _smootherstep(sw))
                base_z = _lerp(0.155, 0.105, _smootherstep(sw))
                fz = base_z + 0.24 * (math.sin(math.pi * sw) ** 1.35) + 0.06 * (math.sin(math.pi * min(1.0, sw / 0.72)) ** 1.5)
                fp = _lerp(34.0, 42.0, _smoothstep(sw / 0.35)) if sw < 0.35 else _lerp(42.0, -14.0, _smootherstep((sw - 0.35) / 0.65))
                tp = _lerp(-30.0, 0.0, _smoothstep(min(1.0, sw / 0.25)))
            s.set_leg_ik(side, (sign * 0.13 * w, fy, fz), knee_pole=(sign * 0.16, -1.0, 0.28),
                         foot_pitch=fp, foot_yaw=sign * 4.0, toe_pitch=tp)

        run_leg('L', u)
        run_leg('R', u + 0.5)

        arm_sw = math.cos(ph - 0.15)
        if style == 'hammer':
            s.set_arm_ik('R', (-0.36 * w, -0.10 - 0.05 * stride_cos, 1.28 + 0.04 * bounce),
                         elbow_pole=(-0.55, 0.35, -0.75), finger_curl=86.0, weapon_dir=(0.14, 0.72, 0.68))
            s.aim_weapon('Weapon_R', (0.14, 0.72, 0.68), (0.0, -0.68, 0.72))
            s.set_arm_ik('L', (0.28 * w, 0.20 * arm_sw - 0.12, 1.02 + 0.08 * (-arm_sw)),
                         elbow_pole=(0.35, 0.65, -0.68), finger_curl=68.0)
        elif style in ('rifle', 'cannon'):
            # Hold firearm / cannon ready forward while sprinting!
            s.set_arm_ik('R', (-0.24 * w, -0.22, 1.06 + 0.04 * bounce), elbow_pole=(-0.82, 0.50, -0.45), finger_curl=84.0)
            s.aim_weapon('Weapon_R', (0.20, -0.96, 0.12 + 0.04 * bounce), (0.0, -0.12, -0.98))
            s.set_arm_ik('L', (0.06 * w, -0.42, 1.12 + 0.04 * bounce), elbow_pole=(0.65, 0.35, -0.70), finger_curl=78.0)
        elif dual:
            # Dual blades / axes swept aggressively back-outward!
            s.set_arm_ik('R', (-0.36 * w, 0.26 - 0.08 * arm_sw, 0.96 + 0.04 * bounce), elbow_pole=(-0.88, 0.40, 0.25), finger_curl=86.0)
            s.aim_weapon('Weapon_R', (-0.22, 0.94, 0.22), (0.0, 0.15, -1.0))
            s.set_arm_ik('L', (0.36 * w, 0.26 + 0.08 * arm_sw, 0.96 + 0.04 * bounce), elbow_pole=(0.88, 0.40, 0.25), finger_curl=86.0)
            s.aim_weapon('Weapon_L', (0.22, 0.94, 0.22), (0.0, 0.15, -1.0))
        elif style == 'brawler':
            # Explosive athletic arm pump!
            s.set_arm_ik('R', (-0.24 * w, -0.24 * arm_sw - 0.08, 1.06 + 0.10 * arm_sw + 0.03 * bounce), elbow_pole=(-0.22, 0.88, -0.45), finger_curl=88.0)
            s.set_arm_ik('L', (0.24 * w, 0.24 * arm_sw - 0.08, 1.06 - 0.10 * arm_sw + 0.03 * bounce), elbow_pole=(0.22, 0.88, -0.45), finger_curl=88.0)
            s.aim_weapon('Weapon_R', (0.0, -1.0, 0.0))
            s.aim_weapon('Weapon_L', (0.0, -1.0, 0.0))
        else:
            # Weapon trailed aerodynamically back-right (Spear, Scythe, Halberd, Staff)
            s.set_arm_ik('R', (-0.34 * w, 0.26 - 0.06 * stride_cos, 0.98 + 0.045 * bounce), elbow_pole=(-0.85, 0.35, 0.35), finger_curl=84.0)
            s.aim_weapon('Weapon_R', (-0.18, 0.94, 0.26 + 0.05 * bounce), (0.0, 0.18, -0.98))
            s.set_arm_ik('L', (0.24 * w, 0.22 * arm_sw - 0.10, 1.02 + 0.09 * (-arm_sw) + 0.03 * bounce), elbow_pole=(0.18, 0.88, -0.45), finger_curl=58.0)

        s.animate_secondary(elev_z=0.14 + 0.04 * bounce, wind_x=-0.10 * stride_cos, wave_amp=0.22, phase=ph * 2.0,
                            tasset_flare=24.0, wing_flap=-8.0 + 10.0 * bounce, wing_sweep=34.0, orb_phase=ph * 2.0)

    def eval_jump(s, u):
        e = _ease_out_cubic(u)
        tuck = _smootherstep(_seg_t(u, 0.05, 0.65))
        s.set_spine(
            hips_offset=(0.0, -0.02 * e, -0.14 * (1.0 - e) + 0.08 * tuck),
            hips_rot=(22.0 * (1.0 - e) + 12.0 * e, 0.0, -18.0),
            spine_rot=(8.0, 0.0, -4.0),
            chest_rot=(6.0 + 4.0 * tuck, 0.0, 12.0),
            neck_rot=(-10.0, 0.0, 4.0),
            head_rot=(-12.0, 0.0, 6.0),
        )
        s.set_leg_ik('L', (0.16 * w, _lerp(-0.18, -0.28, tuck), _lerp(0.12, 0.46, tuck)), knee_pole=(0.24, -1.0, 0.45), foot_pitch=_lerp(18.0, 38.0, tuck))
        s.set_leg_ik('R', (-0.18 * w, _lerp(0.18, 0.30, tuck), _lerp(0.105, 0.22, tuck)), knee_pole=(-0.25, -0.9, 0.22), foot_pitch=_lerp(28.0, 44.0, tuck))
        s.set_arm_ik('R', _lerp3(IDLE['hand_r'], (-0.34 * w, 0.10, 1.28), tuck), elbow_pole=(-0.85, 0.55, -0.25), finger_curl=84.0)
        s.aim_weapon('Weapon_R', _slerp_dir(IDLE['blade_dir'], (-0.30, 0.55, 0.78), tuck), (0.2, -0.6, -0.75))
        s.set_arm_ik('L', _lerp3(IDLE['hand_l'], (0.28 * w, -0.30, 1.40), tuck), elbow_pole=(0.82, 0.40, -0.40), finger_curl=40.0)
        if 'Weapon_L' in s.bones:
            s.aim_weapon('Weapon_L', _slerp_dir(IDLE['blade_l_dir'], (0.30, 0.45, 0.80), tuck))
        s.animate_secondary(elev_z=_lerp(-0.30, -0.82, tuck), wind_x=0.14, wave_amp=0.16, phase=u * 5.0,
                            tasset_flare=26.0, wing_flap=_lerp(-22.0, 34.0, tuck), wing_sweep=18.0, orb_phase=u * 6.0)

    def eval_fall(s, u):
        ph = 2.0 * math.pi * u
        fl = math.sin(ph)
        s.set_spine(
            hips_offset=(0.0, 0.0, 0.02 * fl),
            hips_rot=(18.0 + 2.0 * fl, 0.0, -18.0),
            spine_rot=(6.0, 0.0, -4.0),
            chest_rot=(8.0 + 2.0 * fl, 0.0, 12.0),
            neck_rot=(-10.0, 0.0, 4.0),
            head_rot=(-12.0, 0.0, 6.0),
        )
        s.set_leg_ik('L', (0.16 * w, -0.24, 0.30 + 0.025 * fl), knee_pole=(0.25, -1.0, 0.35), foot_pitch=24.0 + 4.0 * fl)
        s.set_leg_ik('R', (-0.19 * w, 0.24, 0.24 - 0.025 * fl), knee_pole=(-0.28, -0.9, 0.25), foot_pitch=30.0 - 4.0 * fl)
        s.set_arm_ik('R', (-0.30 * w, 0.02, 1.26 + 0.03 * fl), elbow_pole=(-0.85, 0.50, -0.25), finger_curl=84.0)
        s.aim_weapon('Weapon_R', (0.38, -0.78, 0.48 + 0.04 * fl), (0.2, -0.6, -0.75))
        s.set_arm_ik('L', (0.28 * w, -0.32, 1.38 + 0.03 * math.cos(ph)), elbow_pole=(0.82, 0.4, -0.4), finger_curl=38.0)
        if 'Weapon_L' in s.bones:
            s.aim_weapon('Weapon_L', (-0.36, -0.74, 0.52 - 0.04 * fl))
        s.animate_secondary(elev_z=0.70 + 0.06 * fl, wind_x=-0.16, wave_amp=0.22, phase=ph * 2.0,
                            tasset_flare=24.0, wing_flap=26.0 + 12.0 * fl, wing_sweep=10.0, orb_phase=ph)

    def eval_jab1(s, u):
        if style == 'brawler':
            # Blazing left-right lightning jab punch!
            coil = dict(IDLE, hips_rot=(12.0, 0.0, -38.0), chest_rot=(12.0, 0.0, -16.0),
                        hand_r=(-0.24 * w, 0.04, 1.16), hand_l=(0.14 * w, -0.34, 1.26))
            punch = dict(IDLE, hips_off=(0.0, -0.14, -0.13), hips_rot=(18.0, 0.0, 26.0), chest_rot=(14.0, 0.0, 24.0),
                         head_rot=(-12.0, 0.0, -24.0), foot_l=(0.16 * w, -0.42, 0.105),
                         hand_r=(-0.02, -0.76, 1.24), elbow_r=(-0.75, 0.35, -0.55),
                         hand_l=(0.26 * w, -0.06, 1.18))
            if u < 0.22:
                _apply_pose_dict(s, _blend_pose(IDLE, coil, _smootherstep(u / 0.22), IDLE))
            elif u < 0.54:
                _apply_pose_dict(s, _blend_pose(coil, punch, _ease_out_cubic((u - 0.22) / 0.32), IDLE))
            else:
                _apply_pose_dict(s, _blend_pose(punch, IDLE, _smootherstep((u - 0.54) / 0.46), IDLE))
            return

        if style in ('rifle', 'cannon'):
            # Snappy recoil shot / barrel blast!
            aim = dict(IDLE, hips_off=(0.0, -0.04, -0.11), hips_rot=(12.0, 0.0, -28.0),
                       hand_r=(-0.20 * w, -0.26, 1.18), hand_l=(0.04 * w, -0.52, 1.20),
                       blade_dir=(0.04, -0.99, 0.06))
            kick = dict(IDLE, hips_off=(0.0, 0.14, -0.09), hips_rot=(-6.0, 0.0, -34.0), chest_rot=(-10.0, 0.0, -6.0),
                        hand_r=(-0.24 * w, -0.04, 1.28), hand_l=(0.08 * w, -0.30, 1.34),
                        blade_dir=(0.06, -0.90, 0.42))
            if u < 0.24:
                _apply_pose_dict(s, _blend_pose(IDLE, aim, _smootherstep(u / 0.24), IDLE))
            elif u < 0.48:
                _apply_pose_dict(s, _blend_pose(aim, kick, _ease_out_cubic((u - 0.24) / 0.24), IDLE))
            else:
                _apply_pose_dict(s, _blend_pose(kick, IDLE, _smootherstep((u - 0.48) / 0.52), IDLE))
            return

        if style == 'spear':
            # Lightning forward spear thrust!
            coil = dict(IDLE, hips_off=(0.0, 0.10, -0.13), hips_rot=(14.0, 0.0, -44.0), chest_rot=(10.0, 0.0, -16.0),
                        hand_r=(-0.28 * w, 0.16, 1.08), hand_l=(0.08 * w, -0.30, 1.16), blade_dir=(0.04, -0.99, 0.08))
            thrust = dict(IDLE, hips_off=(0.0, -0.24, -0.18), hips_rot=(26.0, 0.0, -26.0), chest_rot=(12.0, 0.0, -10.0),
                          foot_l=(0.16 * w, -0.54, 0.105), hand_r=(-0.06, -0.78, 1.12), hand_l=(0.34 * w, 0.18, 1.18),
                          blade_dir=(0.02, -0.998, 0.04), wing_flap=-16.0, wing_sweep=38.0)
            if u < 0.24:
                _apply_pose_dict(s, _blend_pose(IDLE, coil, _smootherstep(u / 0.24), IDLE))
            elif u < 0.52:
                _apply_pose_dict(s, _blend_pose(coil, thrust, _ease_out_cubic((u - 0.24) / 0.28), IDLE))
            else:
                _apply_pose_dict(s, _blend_pose(thrust, IDLE, _smootherstep((u - 0.52) / 0.48), IDLE))
            return

        # Wide horizontal cleave / sweep (Hammer, Scythe, Halberd, Staff, Dual Blades, Dual Axes)
        wind = dict(
            IDLE,
            hips_off=(0.02, 0.05, -0.14), hips_rot=(14.0, -3.0, -44.0),
            spine_rot=(8.0, -2.0, -14.0), chest_rot=(8.0, -4.0, -22.0),
            neck_rot=(-8.0, 0.0, 32.0), head_rot=(-8.0, 0.0, 38.0),
            hand_r=_arc_pos((-0.02, -0.12, 1.14), 0.46 * max(1.0, w * 0.95), math.radians(-115), 'horiz', -0.04),
            blade_dir=(-0.72, 0.56, 0.40), edge_dir=(0.45, -0.85, -0.22),
            scarf_z=-0.22, scarf_x=-0.34, tasset=18.0,
        )
        end_p = dict(
            IDLE,
            hips_off=(-0.02, -0.14, -0.155), hips_rot=(20.0, 3.0, 38.0),
            spine_rot=(9.0, 2.5, 18.0), chest_rot=(8.0, 4.0, 28.0),
            neck_rot=(-11.0, 0.0, -30.0), head_rot=(-13.0, 0.0, -34.0),
            foot_l=(0.17 * w, -0.44, 0.105),
            hand_r=_arc_pos((0.02, -0.12, 1.10), 0.48, math.radians(84.0), 'horiz', -0.04),
            elbow_r=(-0.10, -0.38, -0.88),
            blade_dir=(0.90, 0.38, 0.16), edge_dir=(-0.40, 0.88, -0.20),
            hand_l=(0.38 * w, 0.16, 1.04), scarf_z=-0.10, scarf_x=0.48, tasset=20.0,
        )
        if u < 0.24:
            _apply_pose_dict(s, _blend_pose(IDLE, wind, _smootherstep(u / 0.24), IDLE))
        elif u < 0.56:
            raw = (u - 0.24) / 0.32
            k = _smootherstep(raw)
            p = _blend_pose(wind, end_p, k, IDLE)
            ang = math.radians(_lerp(-115.0, 84.0, k))
            p['hand_r'] = _arc_pos((0.02, -0.12, 1.12), 0.50, ang, 'horiz', -0.04)
            b_ang = math.radians(_lerp(-130.0, 106.0, _ease_out_cubic(raw)))
            p['blade_dir'] = (math.sin(b_ang), -math.cos(b_ang), _lerp(0.32, 0.14, raw))
            p['scarf_ph'] = u * 10.0
            _apply_pose_dict(s, p)
        else:
            _apply_pose_dict(s, _blend_pose(end_p, IDLE, _smootherstep((u - 0.56) / 0.44), IDLE))

    def eval_jab2(s, u):
        if style == 'brawler' or dual:
            # Left-hand rising hook / off-hand reverse slash!
            coil = dict(IDLE, hips_rot=(14.0, 0.0, 34.0), chest_rot=(10.0, 0.0, 22.0),
                        hand_l=(0.36 * w, 0.08, 0.94), blade_l_dir=(0.76, 0.48, -0.44),
                        hand_r=(-0.34 * w, 0.12, 1.06))
            strike = dict(IDLE, hips_off=(0.0, -0.14, -0.12), hips_rot=(16.0, -4.0, -34.0), chest_rot=(10.0, -4.0, -24.0),
                          head_rot=(-10.0, 0.0, 26.0), foot_l=(0.16 * w, -0.40, 0.105),
                          hand_l=(-0.16, -0.68, 1.38), elbow_l=(0.65, -0.25, -0.70),
                          blade_l_dir=(-0.72, -0.48, 0.50), hand_r=(-0.36 * w, 0.16, 1.04))
            if u < 0.24:
                _apply_pose_dict(s, _blend_pose(IDLE, coil, _smootherstep(u / 0.24), IDLE))
            elif u < 0.56:
                raw = (u - 0.24) / 0.32
                p = _blend_pose(coil, strike, _ease_out_cubic(raw), IDLE)
                arc = math.sin(raw * math.pi)
                hl = p['hand_l']
                p['hand_l'] = (hl[0] + 0.16 * arc, hl[1] - 0.22 * arc, hl[2])
                _apply_pose_dict(s, p)
            else:
                _apply_pose_dict(s, _blend_pose(strike, IDLE, _smootherstep((u - 0.56) / 0.44), IDLE))
            return

        # Reverse diagonal rising slash / wave (all single-weapon heroes)
        low_coil = dict(
            IDLE, hips_off=(0.02, -0.08, -0.20), hips_rot=(24.0, 4.0, 34.0),
            spine_rot=(10.0, 4.0, 14.0), chest_rot=(10.0, 5.0, 20.0),
            neck_rot=(-14.0, 0.0, -28.0), head_rot=(-16.0, 0.0, -32.0),
            hand_r=(0.28, -0.32, 0.80), elbow_r=(-0.18, -0.25, -0.92),
            blade_dir=(0.76, -0.26, -0.58), hand_l=(0.36 * w, 0.08, 1.02),
        )
        high_fin = dict(
            IDLE, hips_off=(-0.02, -0.10, -0.05), hips_rot=(4.0, -6.0, -34.0),
            spine_rot=(-4.0, -4.0, -14.0), chest_rot=(-8.0, -6.0, -22.0),
            neck_rot=(4.0, 0.0, 28.0), head_rot=(4.0, 0.0, 32.0),
            hand_r=(-0.36 * w, -0.32, 1.56), elbow_r=(-0.86, 0.22, -0.45),
            blade_dir=(-0.64, -0.28, 0.72), hand_l=(0.28 * w, -0.16, 1.00),
        )
        if u < 0.26:
            _apply_pose_dict(s, _blend_pose(IDLE, low_coil, _smootherstep(u / 0.26), IDLE))
        elif u < 0.62:
            raw = (u - 0.26) / 0.36
            k = _smootherstep(raw)
            p = _blend_pose(low_coil, high_fin, k, IDLE)
            arc = math.sin(k * math.pi)
            hr = p['hand_r']
            p['hand_r'] = (hr[0], hr[1] - 0.24 * arc, hr[2] + 0.06 * arc)
            p['blade_dir'] = tuple(_slerp_dir(low_coil['blade_dir'], (0.05, -0.95, 0.30), min(1.0, k * 2.0)) if k < 0.5
                                   else _slerp_dir((0.05, -0.95, 0.30), high_fin['blade_dir'], (k - 0.5) * 2.0))
            _apply_pose_dict(s, p)
        else:
            _apply_pose_dict(s, _blend_pose(high_fin, IDLE, _smootherstep((u - 0.62) / 0.38), IDLE))

    def eval_jab3(s, u):
        if style == 'brawler':
            # High spinning roundhouse lightning kick!
            wind = dict(IDLE, hips_rot=(12.0, 0.0, -60.0), chest_rot=(10.0, 0.0, -30.0))
            kick = dict(IDLE, hips_off=(0.0, -0.14, -0.06), hips_rot=(-14.0, 24.0, 72.0),
                        chest_rot=(-12.0, 14.0, 24.0), head_rot=(8.0, 0.0, -56.0),
                        foot_l=(0.14 * w, -0.12, 0.105),
                        foot_r=(-0.06, -0.82, 1.18), knee_r=(-0.55, -0.45, 0.65), fp_r=45.0,
                        hand_r=(-0.38 * w, 0.14, 1.12), hand_l=(0.34 * w, 0.10, 1.24))
            if u < 0.26:
                _apply_pose_dict(s, _blend_pose(IDLE, wind, _smootherstep(u / 0.26), IDLE))
            elif u < 0.56:
                _apply_pose_dict(s, _blend_pose(wind, kick, _ease_out_cubic((u - 0.26) / 0.30), IDLE))
            else:
                _apply_pose_dict(s, _blend_pose(kick, IDLE, _smootherstep((u - 0.56) / 0.44), IDLE))
            return

        if heavy:
            # Massive Overhead Smash (Titan Hammer / Frost Halberd / Berserk Double-Axe Slam!)
            # Natural downward-forward elbows + true two-handed shaft grip for single-hammer!
            hoist_bd = Vector((0.02, 0.52, 0.85)).normalized()
            hoist_hr = Vector((-0.14 * w, -0.04, 1.78))
            hoist_hl = Vector((0.22 * w, 0.06, 1.78)) if dual else (hoist_hr - hoist_bd * 0.22)

            slam_bd = Vector((0.02, -0.86, -0.50)).normalized()
            slam_hr = Vector((-0.12 * w, -0.58, 0.64))
            slam_hl = Vector((0.18 * w, -0.58, 0.64)) if dual else (slam_hr - slam_bd * 0.22)

            hoist = dict(
                IDLE, hips_off=(0.0, 0.08, -0.06), hips_rot=(-14.0, 0.0, -10.0),
                spine_rot=(-8.0, 0.0, 0.0), chest_rot=(-12.0, 0.0, 0.0),
                head_rot=(10.0, 0.0, 8.0),
                hand_r=tuple(hoist_hr), elbow_r=(-0.55, -0.55, -0.62),
                blade_dir=tuple(hoist_bd), edge_dir=(0.0, -0.85, 0.52),
                hand_l=tuple(hoist_hl), elbow_l=(0.55, -0.55, -0.62),
                curl_l=82.0,
                blade_l_dir=(-0.04, 0.52, 0.85),
            )
            slam = dict(
                IDLE, hips_off=(0.0, -0.20, -0.24), hips_rot=(34.0, 0.0, 10.0),
                spine_rot=(14.0, 0.0, 5.0), chest_rot=(14.0, 0.0, 6.0),
                neck_rot=(-22.0, 0.0, -6.0), head_rot=(-24.0, 0.0, -8.0),
                foot_l=(0.20 * w, -0.50, 0.105), foot_r=(-0.24 * w, 0.28, 0.105),
                hand_r=tuple(slam_hr), elbow_r=(-0.62, 0.25, -0.74),
                blade_dir=tuple(slam_bd), edge_dir=(0.0, 0.50, -0.86),
                hand_l=tuple(slam_hl), elbow_l=(0.62, 0.25, -0.74),
                curl_l=82.0,
                blade_l_dir=(-0.02, -0.86, -0.50), tasset=28.0,
            )
            if u < 0.32:
                _apply_pose_dict(s, _blend_pose(IDLE, hoist, _smootherstep(u / 0.32), IDLE))
            elif u < 0.56:
                raw = (u - 0.32) / 0.24
                k = _ease_out_cubic(raw)
                p = _blend_pose(hoist, slam, k, IDLE)
                ang = math.radians(_lerp(90.0, -36.0, k))
                hr_v = Vector(_arc_pos((-0.10 * w, -0.14, 1.18), 0.60, ang, 'vert_front', -0.02))
                bd_v = _slerp_dir(hoist_bd, slam_bd, k)
                p['hand_r'] = tuple(hr_v)
                p['blade_dir'] = tuple(bd_v)
                if dual:
                    p['hand_l'] = _arc_pos((0.14 * w, -0.14, 1.18), 0.60, ang, 'vert_front', 0.04)
                else:
                    p['hand_l'] = tuple(hr_v - bd_v * 0.22)
                p['blade_l_dir'] = tuple(_slerp_dir((-0.02, 0.52, 0.85), (-0.02, -0.86, -0.50), k))
                _apply_pose_dict(s, p)
            elif u < 0.74:
                _apply_pose_dict(s, slam)
            else:
                _apply_pose_dict(s, _blend_pose(slam, IDLE, _smootherstep((u - 0.74) / 0.26), IDLE))
            return

        if style == 'dual_blades':
            # Twin cross-scissor X-cleave!
            coil = dict(IDLE, hips_off=(0.0, 0.08, -0.18), hips_rot=(18.0, 0.0, 0.0),
                        hand_r=(0.16, -0.34, 1.24), hand_l=(-0.16, -0.34, 1.24),
                        blade_dir=(0.75, -0.52, 0.40), blade_l_dir=(-0.75, -0.52, 0.40))
            cleave = dict(IDLE, hips_off=(0.0, -0.22, -0.22), hips_rot=(26.0, 0.0, 0.0),
                          foot_l=(0.18 * w, -0.52, 0.105),
                          hand_r=(-0.56 * w, -0.24, 1.06), hand_l=(0.56 * w, -0.24, 1.06),
                          blade_dir=(-0.86, -0.44, 0.22), blade_l_dir=(0.86, -0.44, 0.22))
            if u < 0.28:
                _apply_pose_dict(s, _blend_pose(IDLE, coil, _smootherstep(u / 0.28), IDLE))
            elif u < 0.56:
                _apply_pose_dict(s, _blend_pose(coil, cleave, _ease_out_cubic((u - 0.28) / 0.28), IDLE))
            else:
                _apply_pose_dict(s, _blend_pose(cleave, IDLE, _smootherstep((u - 0.56) / 0.44), IDLE))
            return

        # Explosive lunge thrust / arcane blast / sniper heavy shot
        coil = dict(IDLE, hips_off=(0.0, 0.14, -0.16), hips_rot=(16.0, -4.0, -48.0),
                    chest_rot=(6.0, 0.0, -18.0), hand_r=(-0.26 * w, 0.18, 1.06),
                    blade_dir=(0.04, -0.99, 0.06))
        thrust = dict(IDLE, hips_off=(0.0, -0.26, -0.22), hips_rot=(32.0, 0.0, -32.0),
                      chest_rot=(10.0, 0.0, -14.0), foot_l=(0.16 * w, -0.60, 0.105),
                      hand_r=(-0.08, -0.80, 1.08), hand_l=(0.36 * w, 0.22, 1.14),
                      blade_dir=(0.02, -0.998, 0.04), wing_flap=-18.0, wing_sweep=42.0)
        if u < 0.28:
            _apply_pose_dict(s, _blend_pose(IDLE, coil, _smootherstep(u / 0.28), IDLE))
        elif u < 0.52:
            _apply_pose_dict(s, _blend_pose(coil, thrust, _ease_out_cubic((u - 0.28) / 0.24), IDLE))
        elif u < 0.72:
            _apply_pose_dict(s, thrust)
        else:
            _apply_pose_dict(s, _blend_pose(thrust, IDLE, _smootherstep((u - 0.72) / 0.28), IDLE))

    def eval_up_slash(s, u):
        crouch = dict(
            IDLE, hips_off=(0.0, 0.02, -0.26), hips_rot=(30.0, 0.0, -26.0),
            chest_rot=(12.0, 0.0, -14.0), head_rot=(-22.0, 0.0, 22.0),
            hand_r=(-0.28 * w, -0.20, 0.64), blade_dir=(-0.18, -0.84, -0.50),
            hand_l=(0.24 * w, -0.24, 0.78), wing_flap=-26.0, wing_sweep=24.0, tasset=26.0,
        )
        apex = dict(
            IDLE, hips_off=(0.0, -0.06, 0.18), hips_rot=(-16.0, 4.0, 22.0),
            spine_rot=(-10.0, 4.0, 12.0), chest_rot=(-12.0, 4.0, 16.0),
            head_rot=(10.0, 0.0, -24.0),
            foot_l=(0.18 * w, -0.30, 0.44), foot_r=(-0.18 * w, 0.16, 0.18),
            fp_l=32.0, fp_r=36.0,
            hand_r=(0.0, -0.28, 1.90), elbow_r=(-0.55, -0.55, 0.30),
            blade_dir=(0.08, -0.22, 0.96), edge_dir=(0.0, -0.96, -0.22),
            hand_l=(0.34 * w, 0.12, 1.24 if not dual else 1.84),
            blade_l_dir=(-0.10, -0.22, 0.96),
            wing_flap=38.0, wing_sweep=6.0, scarf_z=-0.70, tasset=26.0,
        )
        if u < 0.24:
            _apply_pose_dict(s, _blend_pose(IDLE, crouch, _smootherstep(u / 0.24), IDLE))
        elif u < 0.56:
            raw = (u - 0.24) / 0.32
            k = _ease_out_cubic(raw)
            p = _blend_pose(crouch, apex, k, IDLE)
            ang = math.radians(_lerp(-42.0, 86.0, k))
            p['hand_r'] = _arc_pos((-0.10 * w, -0.10, 1.24), 0.62, ang, 'vert_front', 0.10)
            b_ang = math.radians(_lerp(-35.0, 100.0, k))
            p['blade_dir'] = (0.08 * math.sin(b_ang), -math.cos(b_ang), math.sin(b_ang))
            _apply_pose_dict(s, p)
        elif u < 0.72:
            _apply_pose_dict(s, apex)
        else:
            k = _smootherstep((u - 0.72) / 0.28)
            p = _blend_pose(apex, IDLE, k, IDLE)
            p['foot_l'] = (p['foot_l'][0], p['foot_l'][1], max(0.105, p['foot_l'][2]))
            p['foot_r'] = (p['foot_r'][0], p['foot_r'][1], max(0.105, p['foot_r'][2]))
            _apply_pose_dict(s, p)

    def eval_iai_dash(s, u):
        # Signature Special / Charge / Beam / Dash pose tailored to fighter archetype!
        if ranged:
            # Braced heavy beam / flamethrower / arcane laser stance!
            charge = dict(IDLE, hips_off=(0.0, 0.08, -0.16), hips_rot=(16.0, 0.0, -34.0),
                          hand_r=(-0.24 * w, -0.14, 1.18), hand_l=(0.04 * w, -0.44, 1.20),
                          blade_dir=(0.04, -0.99, 0.06))
            fire = dict(IDLE, hips_off=(0.0, -0.12, -0.18), hips_rot=(20.0, 0.0, -28.0),
                        foot_l=(0.18 * w, -0.50, 0.105),
                        hand_r=(-0.18 * w, -0.34, 1.16), hand_l=(0.06 * w, -0.60, 1.18),
                        blade_dir=(0.02, -0.999, 0.02), scarf_z=0.22, scarf_amp=0.28)
            if u < 0.26:
                _apply_pose_dict(s, _blend_pose(IDLE, charge, _smootherstep(u / 0.26), IDLE))
            elif u < 0.44:
                _apply_pose_dict(s, _blend_pose(charge, fire, _ease_out_cubic((u - 0.26) / 0.18), IDLE))
            elif u < 0.76:
                p = dict(fire)
                p['hips_off'] = (0.0, -0.12 + 0.015 * math.sin(u * 45.0), -0.18)
                p['scarf_ph'] = u * 18.0
                _apply_pose_dict(s, p)
            else:
                _apply_pose_dict(s, _blend_pose(fire, IDLE, _smootherstep((u - 0.76) / 0.24), IDLE))
            return

        # Explosive Melee Dash Slash / Jet Ram / Blink Strike!
        coil = dict(IDLE, hips_off=(0.0, 0.06, -0.26), hips_rot=(34.0, 0.0, -32.0),
                    chest_rot=(14.0, 0.0, -14.0), head_rot=(-28.0, 0.0, 26.0),
                    hand_r=(-0.34 * w, 0.18, 0.90), blade_dir=(-0.55, 0.75, 0.35),
                    hand_l=(0.24 * w, -0.26, 0.86), wing_flap=-18.0, wing_sweep=36.0, tasset=26.0)
        dash = dict(IDLE, hips_off=(0.0, -0.28, -0.22), hips_rot=(38.0, -4.0, 26.0),
                    chest_rot=(14.0, -4.0, 20.0), head_rot=(-30.0, 0.0, -28.0),
                    foot_l=(0.18 * w, -0.60, 0.105), foot_r=(-0.22 * w, 0.40, 0.14), fp_r=32.0,
                    hand_r=(-0.50 * w, -0.34, 1.02), blade_dir=(-0.74, -0.64, 0.18),
                    hand_l=(0.44 * w, -0.20 if dual else 0.16, 1.00),
                    blade_l_dir=(0.74, -0.64, 0.18),
                    wing_flap=24.0, wing_sweep=44.0, scarf_z=0.24, scarf_amp=0.26, tasset=30.0)
        if u < 0.28:
            _apply_pose_dict(s, _blend_pose(IDLE, coil, _smootherstep(u / 0.28), IDLE))
        elif u < 0.56:
            _apply_pose_dict(s, _blend_pose(coil, dash, _ease_out_cubic((u - 0.28) / 0.28), IDLE))
        elif u < 0.76:
            _apply_pose_dict(s, dash)
        else:
            _apply_pose_dict(s, _blend_pose(dash, IDLE, _smootherstep((u - 0.76) / 0.24), IDLE))

    def eval_parry(s, u):
        parry = dict(
            IDLE, hips_off=(0.0, 0.04, -0.145), hips_rot=(12.0, 0.0, -18.0),
            chest_rot=(6.0, 0.0, 10.0), head_rot=(-10.0, 0.0, 8.0),
            foot_l=(0.20 * w, -0.28, 0.105), foot_r=(-0.24 * w, 0.24, 0.105),
            hand_r=(-0.16 * w, -0.34, 1.08), elbow_r=(-0.85, 0.25, -0.65),
            blade_dir=(0.56, -0.24, 0.79), edge_dir=(-0.55, -0.80, 0.22),
            hand_l=(0.16 * w, -0.34, 1.24), elbow_l=(0.85, 0.35, -0.50),
            blade_l_dir=(-0.56, -0.24, 0.79), wing_flap=-12.0, wing_sweep=-18.0,
        )
        if u < 0.22:
            _apply_pose_dict(s, _blend_pose(IDLE, parry, _ease_out_cubic(u / 0.22), IDLE))
        elif u < 0.78:
            p = dict(parry)
            pulse = math.sin(((u - 0.22) / 0.56) * math.pi * 2.0)
            p['hips_off'] = (0.0, 0.04, -0.145 + 0.012 * pulse)
            p['scarf_ph'] = u * 8.0
            _apply_pose_dict(s, p)
        else:
            _apply_pose_dict(s, _blend_pose(parry, IDLE, _smootherstep((u - 0.78) / 0.22), IDLE))

    def eval_hitstun(s, u):
        recoil = dict(
            IDLE, hips_off=(0.0, 0.14, -0.11), hips_rot=(-16.0, 6.0, 16.0),
            spine_rot=(-15.0, 4.0, 8.0), chest_rot=(-18.0, 4.0, 12.0),
            neck_rot=(-14.0, 0.0, -8.0), head_rot=(-20.0, 0.0, -10.0),
            hand_r=(-0.44 * w, -0.10, 1.26), blade_dir=(-0.60, -0.25, 0.75),
            hand_l=(0.44 * w, -0.12, 1.34), blade_l_dir=(0.60, -0.25, 0.75),
            scarf_z=0.38, scarf_x=-0.38, scarf_amp=0.24, wing_flap=-26.0, tasset=18.0,
        )
        if u < 0.22:
            _apply_pose_dict(s, _blend_pose(IDLE, recoil, _ease_out_cubic(u / 0.22), IDLE))
        elif u < 0.55:
            _apply_pose_dict(s, recoil)
        else:
            _apply_pose_dict(s, _blend_pose(recoil, IDLE, _smootherstep((u - 0.55) / 0.45), IDLE))

    def eval_dodge_roll(s, u):
        tuck = dict(
            IDLE, hips_off=(0.0, -0.04, -0.34), hips_rot=(56.0, 0.0, 0.0),
            spine_rot=(24.0, 0.0, 0.0), chest_rot=(22.0, 0.0, 0.0),
            neck_rot=(12.0, 0.0, 0.0), head_rot=(16.0, 0.0, 0.0),
            hand_r=(-0.34 * w, -0.16, 0.72), blade_dir=(-0.2, 0.9, 0.3),
            hand_l=(0.26 * w, -0.32, 0.68), tasset=28.0,
        )
        if u < 0.18:
            _apply_pose_dict(s, _blend_pose(IDLE, tuck, _smootherstep(u / 0.18), IDLE))
        elif u < 0.78:
            r = (u - 0.18) / 0.60
            spin_deg = _smootherstep(r) * 360.0
            rad = math.radians(spin_deg)
            s.set_root_transform(pos=(0.0, 0.0, 0.52 * (1.0 - math.cos(rad))), rot=(spin_deg, 0.0, 0.0))
            s.set_spine(hips_offset=(0.0, 0.0, -0.36), hips_rot=(46.0, 0.0, 0.0),
                        spine_rot=(24.0, 0.0, 0.0), chest_rot=(22.0, 0.0, 0.0),
                        neck_rot=(14.0, 0.0, 0.0), head_rot=(16.0, 0.0, 0.0))
            s.set_leg_ik('L', (0.16 * w, -0.14, 0.26), knee_pole=(0.2, -1.0, 0.4), foot_pitch=30.0)
            s.set_leg_ik('R', (-0.16 * w, -0.06, 0.24), knee_pole=(-0.2, -1.0, 0.4), foot_pitch=30.0)
            s.set_arm_ik('R', (-0.34 * w, -0.14, 0.68), elbow_pole=(-0.85, 0.45, -0.25), finger_curl=84.0)
            s.aim_weapon('Weapon_R', (-0.18, 0.92, 0.30))
            s.set_arm_ik('L', (0.28 * w, -0.26, 0.66), elbow_pole=(0.85, 0.45, -0.35), finger_curl=65.0)
            s.aim_weapon('Weapon_L', (0.18, 0.92, 0.30))
            s.animate_secondary(elev_z=0.15, wind_x=0.12, wave_amp=0.22, phase=u * 14.0, tasset_flare=28.0)
        else:
            _apply_pose_dict(s, _blend_pose(tuck, IDLE, _smootherstep((u - 0.78) / 0.22), IDLE))

    def eval_aerial_spin(s, u):
        spin_deg = _smootherstep(u) * 360.0
        s.set_root_transform(pos=(0.0, 0.0, 0.06 * math.sin(u * math.pi)), rot=(0.0, 0.0, spin_deg))
        s.set_spine(hips_offset=(0.0, 0.0, 0.04), hips_rot=(14.0, 8.0, 0.0),
                    spine_rot=(8.0, 4.0, 10.0), chest_rot=(8.0, 4.0, 14.0),
                    neck_rot=(-10.0, 0.0, -12.0), head_rot=(-12.0, 0.0, -14.0))
        s.set_leg_ik('L', (0.18 * w, -0.24, 0.42), knee_pole=(0.3, -1.0, 0.4), foot_pitch=34.0)
        s.set_leg_ik('R', (-0.20 * w, 0.26, 0.24), knee_pole=(-0.3, -0.9, 0.2), foot_pitch=36.0)
        s.set_arm_ik('R', (-0.54 * w, -0.26, 1.18), elbow_pole=(-0.8, 0.4, -0.4), finger_curl=88.0)
        s.aim_weapon('Weapon_R', (-0.82, -0.54, 0.14), (0.50, -0.82, -0.18))
        s.set_arm_ik('L', (0.50 * w if dual else 0.40 * w, -0.24 if dual else 0.18, 1.20), elbow_pole=(0.8, 0.5, -0.3), finger_curl=60.0)
        s.aim_weapon('Weapon_L', (0.82, -0.54, 0.14), (-0.50, -0.82, -0.18))
        s.animate_secondary(elev_z=0.14, wind_x=-0.55, wave_amp=0.25, phase=u * 12.0,
                            tasset_flare=28.0, wing_flap=24.0, wing_sweep=38.0, orb_phase=u * 12.0)

    def eval_victory(s, u):
        hero = dict(
            IDLE, hips_off=(0.0, 0.0, -0.04), hips_rot=(2.0, -3.0, -24.0),
            spine_rot=(-2.0, -2.0, -4.0), chest_rot=(-5.0, 0.0, 10.0),
            neck_rot=(2.0, 0.0, 8.0), head_rot=(2.0, -3.0, 14.0),
            foot_l=(0.16 * w, -0.16, 0.105), foot_r=(-0.18 * w, 0.16, 0.105),
            hand_r=(-0.30 * w, -0.18, 1.56), elbow_r=(-0.88, 0.25, -0.40),
            blade_dir=(0.14, -0.22, 0.96), edge_dir=(0.0, -0.96, -0.22),
            hand_l=(0.30 * w, -0.14, 1.48 if (dual or style == 'brawler') else 1.02),
            blade_l_dir=(-0.16, -0.22, 0.96),
            wing_flap=34.0, wing_sweep=4.0, scarf_z=-0.24, scarf_x=0.36, tasset=10.0,
        )
        if u < 0.45:
            p = _blend_pose(IDLE, hero, _smootherstep(u / 0.45), IDLE)
            p['scarf_ph'] = u * 10.0
            p['orb_ph'] = u * 8.0
            _apply_pose_dict(s, p)
        else:
            b = math.sin(((u - 0.45) / 0.55) * math.pi * 2.0)
            p = dict(hero)
            p['hips_off'] = (0.0, 0.0, -0.04 + 0.014 * b)
            p['hand_r'] = (hero['hand_r'][0], hero['hand_r'][1], hero['hand_r'][2] + 0.018 * b)
            p['wing_flap'] = 34.0 + 6.0 * b
            p['scarf_ph'] = u * 10.0
            p['orb_ph'] = u * 8.0
            _apply_pose_dict(s, p)

    specs = [
        (f'{prefix}_Idle',       eval_idle,        60, True),
        (f'{prefix}_Run',        eval_run,         24, True),
        (f'{prefix}_Jump',       eval_jump,        24, False),
        (f'{prefix}_Fall',       eval_fall,        24, True),
        (f'{prefix}_Jab1',       eval_jab1,        26, False),
        (f'{prefix}_Jab2',       eval_jab2,        28, False),
        (f'{prefix}_Jab3',       eval_jab3,        34, False),
        (f'{prefix}_UpSlash',    eval_up_slash,    32, False),
        (f'{prefix}_IaiDash',    eval_iai_dash,    36, False),
        (f'{prefix}_Parry',      eval_parry,       30, False),
        (f'{prefix}_Hitstun',    eval_hitstun,     22, False),
        (f'{prefix}_DodgeRoll',  eval_dodge_roll,  28, False),
        (f'{prefix}_AerialSpin', eval_aerial_spin, 24, False),
        (f'{prefix}_Victory',    eval_victory,     60, False),
    ]

    actions = {}
    for name, fn, n_frames, is_loop in specs:
        actions[name] = _bake_dense_action(arm_obj, name, fn, n_frames, is_loop=is_loop)

    arm_obj.animation_data.action = actions[f'{prefix}_Idle']
    bpy.context.scene.frame_start = 1
    bpy.context.scene.frame_end = 60
    bpy.context.scene.frame_set(1)
    return actions


def _finalize_action(arm_obj, action, frame_end, push_nla=True):
    action.use_fake_user = True
    if action.layers and action.slots:
        slot = action.slots[0]
        for layer in action.layers:
            for strip in layer.strips:
                bag = strip.channelbag(slot)
                if bag is None:
                    continue
                for fc in bag.fcurves:
                    for kp in fc.keyframe_points:
                        kp.interpolation = 'BEZIER'
                        kp.handle_left_type = 'AUTO'
                        kp.handle_right_type = 'AUTO'
                    fc.update()

    if push_nla:
        ad = arm_obj.animation_data
        track = ad.nla_tracks.new()
        track.name = action.name
        strip = track.strips.new(action.name, 1, action)
        strip.action_frame_start = 1
        strip.action_frame_end = frame_end
        track.mute = True


def _bake_dense_action(arm_obj, name, eval_fn, num_frames, is_loop=False):
    ad = arm_obj.animation_data or arm_obj.animation_data_create()
    act = bpy.data.actions.new(name=name)
    ad.action = act

    solver = PoseSolver(arm_obj)
    solver.reset_continuity()

    total_keys = num_frames + 1
    for i in range(total_keys):
        frame = 1 + i
        u = (i / float(num_frames)) if is_loop else (i / float(max(1, num_frames)))
        if is_loop and i == num_frames:
            u = 1.0
        solver.begin_pose()
        eval_fn(solver, u)
        solver.insert_keyframe(frame)

    frame_end = num_frames if is_loop else total_keys
    _finalize_action(arm_obj, act, frame_end, push_nla=True)
    return act
