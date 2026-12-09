"""
ronin_anim.py - Fluid, full-body biomechanical skeletal animations for Ronin (30 FPS, dense per-frame IK).
Every animation is evaluated frame-by-frame through continuous 3D motion splines + 2-bone analytical IK +
kinetic-chain overlap (hips -> spine -> chest -> arms -> katana -> scarf), eliminating Euler wobble,
foot-skate, and stop-start Bezier jerkiness.

Coordinate space (Blender -> Unity FBX standard):
  Front = -Y, Back = +Y, Left = +X, Right = -X, Up = +Z, Ground = Z=0.
"""
import math
import bpy
from mathutils import Vector, Matrix, Euler


# ==============================================================================
# Smooth Easing & Spline Math Helpers
# ==============================================================================

def _clamp01(t):
    return 0.0 if t < 0.0 else (1.0 if t > 1.0 else t)


def _lerp(a, b, t):
    return a + (b - a) * t


def _lerp3(a, b, t):
    return (
        a[0] + (b[0] - a[0]) * t,
        a[1] + (b[1] - a[1]) * t,
        a[2] + (b[2] - a[2]) * t,
    )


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


def _ease_in_cubic(t):
    t = _clamp01(t)
    return t * t * t


def _ease_out_back(t, s=1.15):
    """Natural slight overshoot & settle for organic follow-through."""
    t = _clamp01(t) - 1.0
    return 1.0 + t * t * ((s + 1.0) * t + s)


def _seg_t(t, t0, t1):
    if t1 <= t0:
        return 1.0 if t >= t1 else 0.0
    return _clamp01((t - t0) / (t1 - t0))


def _slerp_dir(d0, d1, t):
    """Smooth spherical interpolation between two 3D direction vectors (carves real circular arcs!)."""
    v0 = Vector(d0).normalized()
    v1 = Vector(d1).normalized()
    dot = max(-1.0, min(1.0, v0.dot(v1)))
    if dot > 0.9995:
        return v0.lerp(v1, t).normalized()
    if dot < -0.9995:
        # 180° flip: pick a consistent upward/outward axis
        perp = Vector((0.0, 0.0, 1.0)).cross(v0)
        if perp.length < 1e-4:
            perp = Vector((1.0, 0.0, 0.0)).cross(v0)
        perp.normalize()
        ang = math.pi * t
        return (v0 * math.cos(ang) + perp * math.sin(ang)).normalized()
    theta = math.acos(dot)
    st = math.sin(theta)
    w0 = math.sin((1.0 - t) * theta) / st
    w1 = math.sin(t * theta) / st
    return (v0 * w0 + v1 * w1).normalized()


def _arc_pos(pivot, radius, ang_rad, plane='horiz', tilt_z=0.0):
    """Computes a true circular 3D arc position for slashing hand trajectories."""
    px, py, pz = pivot
    ca, sa = math.cos(ang_rad), math.sin(ang_rad)
    if plane == 'horiz':
        # ang=0 is straight front (-Y), +ang swings toward Left (+X), -ang toward Right (-X)
        return (px + radius * sa, py - radius * ca, pz + tilt_z * sa)
    elif plane == 'vert_front':
        # ang=0 is straight front (-Y), +ang swings UP (+Z), -ang swings DOWN (-Z)
        return (px + tilt_z * sa, py - radius * ca, pz + radius * sa)
    return (px + radius * sa, py - radius * ca, pz)


def _rot_xyz_deg(px=0.0, py=0.0, pz=0.0):
    """
    Character-space rotation matrix (front=-Y, left=+X, up=+Z):
      px > 0: pitch forward (top tilts toward -Y)
      py > 0: roll/lean left (top tilts toward +X)
      pz > 0: yaw left (front -Y turns toward +X)
    """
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
    return Matrix((
        (x.x, y.x, z.x),
        (x.y, y.y, z.y),
        (x.z, y.z, z.z),
    ))


def _solve_2bone_ik(root_pos, target_pos, len1, len2, pole_dir):
    to_tgt = target_pos - root_pos
    dist = to_tgt.length
    min_d = abs(len1 - len2) + 0.012
    max_d = (len1 + len2) - 0.012  # keep tiny natural micro-bend so IK plane normal is ALWAYS well-defined!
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


# ==============================================================================
# Analytical Pose Solver
# ==============================================================================

class PoseSolver:
    def __init__(self, arm_obj):
        self.arm = arm_obj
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
        """
        Aligns bone Y-axis cleanly with y_dir while using parallel-transported Z-axis
        from the previous frame (blended gently toward fallback_z_hint) — GUARANTEES
        ZERO 180-degree axial roll flips on arms, legs, or weapons!
        """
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
        p_world = self._get_parent_world(bname)
        m_rl = self._rest_local(bname)
        base_world = p_world @ m_rl
        rot_delta = _rot_xyz_deg(px, py, pz)
        desired_rot3 = rot_delta @ base_world.to_3x3()
        return self._apply_world_rot(bname, desired_rot3, world_head_offset=world_offset)

    def set_root_transform(self, pos=(0, 0, 0), rot=(0, 0, 0)):
        """Optional full-body root offset/spin (for rolls & aerial spins)."""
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

        if knee_pole is None:
            knee_pole = Vector((sign * 0.22, -1.0, 0.18)).normalized()
        else:
            knee_pole = Vector(knee_pole).normalized()

        knee_pos, ankle_pos, bend_dir = _solve_2bone_ik(hip_head, Vector(foot_pos), l1, l2, knee_pole)

        # bend_dir is strictly perpendicular to hip->ankle, so it NEVER becomes collinear with UpperLeg/LowerLeg!
        ul_rot = self._basis_smooth_twist(b_ul, knee_pos - hip_head, bend_dir)
        self._apply_world_rot(b_ul, ul_rot)

        ll_rot = self._basis_smooth_twist(b_ll, ankle_pos - knee_pos, bend_dir)
        self._apply_world_rot(b_ll, ll_rot)

        # Foot world orientation: foot_pitch > 0 lifts heel (toe push-off), < 0 lifts toe (heel strike)
        ft_rest_rot = self.rest_mat[b_ft].to_3x3()
        ft_rot = _rot_xyz_deg(foot_pitch, foot_roll, foot_yaw) @ ft_rest_rot
        self._apply_world_rot(b_ft, ft_rot)
        self.set_bone_delta_world(b_to, px=toe_pitch)
        return hip_head, knee_pos, ankle_pos

    def set_arm_ik(self, side, hand_pos, elbow_pole=None, shoulder_rot=(0, 0, 0),
                   hand_dir=None, hand_up=None, finger_curl=45.0):
        b_sh, b_ua, b_la, b_ha, b_fg = (
            f'Shoulder.{side}', f'UpperArm.{side}', f'LowerArm.{side}', f'Hand.{side}', f'Fingers.{side}'
        )
        sign = 1.0 if side == 'L' else -1.0

        self.set_bone_delta_world(b_sh, *shoulder_rot)
        sh_w = self.pose_world[b_sh]
        ua_head = (sh_w @ self._rest_local(b_ua)).translation
        l1 = self.rest_len[b_ua]
        l2 = self.rest_len[b_la]

        if elbow_pole is None:
            elbow_pole = Vector((sign * 0.55, 0.72, -0.45)).normalized()
        else:
            elbow_pole = Vector(elbow_pole).normalized()

        elbow_pos, wrist_pos, bend_dir = _solve_2bone_ik(ua_head, Vector(hand_pos), l1, l2, elbow_pole)

        # Keep upper arm & pauldron anatomically oriented with torso forward (never twisting shoulder armor upside down!)
        chest_fwd = Vector((0.0, -1.0, 0.0))
        if 'Chest' in self.pose_world:
            chest_fwd = self.pose_world['Chest'].to_3x3().col[2].normalized()
        z_hint_ua = (chest_fwd * 0.72 + (-bend_dir) * 0.28).normalized()
        z_hint_la = ((-bend_dir) * 0.65 + chest_fwd * 0.35).normalized()

        ua_rot = self._basis_smooth_twist(b_ua, elbow_pos - ua_head, z_hint_ua)
        self._apply_world_rot(b_ua, ua_rot)

        la_rot = self._basis_smooth_twist(b_la, wrist_pos - elbow_pos, z_hint_la)
        self._apply_world_rot(b_la, la_rot)

        if hand_dir is not None:
            hu = Vector(hand_up) if hand_up is not None else Vector((0.0, 0.0, 1.0))
            ha_rot = self._basis_smooth_twist(b_ha, Vector(hand_dir), hu)
            self._apply_world_rot(b_ha, ha_rot)
        else:
            fa_dir = (wrist_pos - elbow_pos).normalized()
            ha_rot = self._basis_smooth_twist(b_ha, fa_dir, z_hint_la)
            self._apply_world_rot(b_ha, ha_rot)

        # Curl fingers cleanly in HAND-LOCAL space so fingers ALWAYS wrap palm/katana grip regardless of arm angle!
        pb_fg = self.arm.pose.bones[b_fg]
        q_fg = Euler((math.radians(finger_curl * 0.25), 0.0, math.radians(-sign * finger_curl * 0.75)), 'XYZ').to_quaternion().normalized()
        if b_fg in self.prev_quats and q_fg.dot(self.prev_quats[b_fg]) < 0.0:
            q_fg.negate()
        pb_fg.rotation_quaternion = q_fg
        self.pose_world[b_fg] = self.pose_world[b_ha] @ self._rest_local(b_fg) @ q_fg.to_matrix().to_4x4()
        return wrist_pos

    def aim_katana(self, blade_dir, edge_dir=None):
        y = Vector(blade_dir).normalized()
        if edge_dir is None:
            edge_dir = Vector((0.0, -1.0, 0.0))
        spine_dir = -Vector(edge_dir).normalized()
        rot3 = self._basis_smooth_twist('Weapon_R', y, spine_dir)
        self._apply_world_rot('Weapon_R', rot3)

    def set_scarf(self, elev_z=-0.35, wind_x=0.12, wave_amp=0.18, phase=0.0):
        """World-space flowing cloth wave across Scarf_0..4: always streams cleanly behind (+Y)."""
        for i in range(5):
            bname = f'Scarf_{i}'
            t = i / 4.0
            wz = elev_z + wave_amp * math.sin(phase - i * 0.90) * (0.45 + 0.55 * t)
            wx = wind_x * (0.5 + 0.7 * t) + (wave_amp * 0.50) * math.cos(phase * 0.85 - i * 1.05) * t
            wy = max(0.65, 1.0 - 0.15 * abs(wz))
            dir_v = Vector((wx, wy, wz)).normalized()
            bank = 0.22 * math.sin(phase * 0.7 - i * 0.75)
            up_v = Vector((bank, -0.15, 1.0)).normalized()
            rot3 = _basis_from_y_and_z(dir_v, up_v)
            self._apply_world_rot(bname, rot3)

    def auto_tassets_and_scabbard(self, extra_flare=12.0, scabbard_pitch=8.0, scabbard_yaw=-8.0):
        self.set_bone_delta_world('Tasset_F', px=-extra_flare * 1.35)
        self.set_bone_delta_world('Tasset_B', px=extra_flare * 1.1)
        self.set_bone_delta_world('Tasset_L', py=extra_flare * 1.15)
        self.set_bone_delta_world('Tasset_R', py=-extra_flare * 1.15)
        self.set_bone_delta_world('Scabbard', px=scabbard_pitch, pz=scabbard_yaw)

    def insert_keyframe(self, frame):
        for pb in self.arm.pose.bones:
            self.prev_quats[pb.name] = pb.rotation_quaternion.copy()
            if pb.name in self.pose_world:
                self.prev_world_rot[pb.name] = self.pose_world[pb.name].to_3x3().copy()
            pb.keyframe_insert(data_path='rotation_quaternion', frame=frame)
            if pb.name in ('Root', 'Hips'):
                pb.keyframe_insert(data_path='location', frame=frame)


# ==============================================================================
# Canonical Idle Parameters (so every combat move blends seamlessly from/to Idle!)
# ==============================================================================

IDLE_BASE = dict(
    hips_off=(0.0, 0.02, -0.095),
    hips_rot=(8.0, 0.0, -24.0),
    spine_rot=(8.0, 0.0, -4.0),
    chest_rot=(6.0, 0.0, 8.0),
    neck_rot=(-8.0, 0.0, 8.0),
    head_rot=(-8.0, 0.0, 12.0),
    foot_l=(0.16, -0.22, 0.105),
    foot_r=(-0.21, 0.24, 0.105),
    hand_r=(-0.26, -0.22, 1.02),
    elbow_r=(-0.85, 0.55, -0.45),
    blade_dir=(0.28, -0.86, 0.42),
    edge_dir=(0.15, -0.35, -0.92),
    hand_l=(0.14, -0.36, 1.18),
    elbow_l=(0.85, 0.45, -0.55),
)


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
                 elbow_pole=d.get('elbow_r', (-0.85, 0.55, -0.45)),
                 shoulder_rot=d.get('sh_r', (0, 0, 0)),
                 finger_curl=d.get('curl_r', 82.0))
    s.aim_katana(d['blade_dir'], d['edge_dir'])
    s.set_arm_ik('L', d['hand_l'],
                 elbow_pole=d.get('elbow_l', (0.85, 0.45, -0.55)),
                 shoulder_rot=d.get('sh_l', (0, 0, 0)),
                 finger_curl=d.get('curl_l', 32.0))
    s.set_scarf(
        elev_z=d.get('scarf_z', -0.35),
        wind_x=d.get('scarf_x', 0.14),
        wave_amp=d.get('scarf_amp', 0.14),
        phase=d.get('scarf_ph', 0.0),
    )
    s.auto_tassets_and_scabbard(
        extra_flare=d.get('tasset', 14.0),
        scabbard_pitch=d.get('scab_p', 8.0),
        scabbard_yaw=d.get('scab_y', -10.0),
    )


def _blend_pose(a, b, t):
    """Smoothly blends all 3D IK targets, torso angles & spherical weapon directions between pose dicts."""
    out = {}
    for k in ('hips_off', 'hips_rot', 'spine_rot', 'chest_rot', 'neck_rot', 'head_rot',
              'foot_l', 'foot_r', 'hand_r', 'hand_l', 'elbow_r', 'elbow_l',
              'knee_l', 'knee_r', 'sh_r', 'sh_l'):
        va = a.get(k, IDLE_BASE.get(k, (0.0, 0.0, 0.0)))
        vb = b.get(k, IDLE_BASE.get(k, (0.0, 0.0, 0.0)))
        out[k] = _lerp3(va, vb, t)
    for k in ('fp_l', 'fy_l', 'tp_l', 'fp_r', 'fy_r', 'tp_r',
              'curl_r', 'curl_l', 'scarf_z', 'scarf_x', 'scarf_amp', 'scarf_ph',
              'tasset', 'scab_p', 'scab_y'):
        va = a.get(k, 0.0 if k not in ('fy_l', 'fy_r', 'curl_r', 'curl_l', 'tasset', 'scab_p', 'scab_y')
                   else {'fy_l': 14.0, 'fy_r': -34.0, 'curl_r': 82.0, 'curl_l': 32.0,
                         'tasset': 14.0, 'scab_p': 8.0, 'scab_y': -10.0}[k])
        vb = b.get(k, va)
        out[k] = _lerp(va, vb, t)
    out['blade_dir'] = tuple(_slerp_dir(a['blade_dir'], b['blade_dir'], t))
    out['edge_dir'] = tuple(_slerp_dir(a['edge_dir'], b['edge_dir'], t))
    # Prevent left/right hands from cutting straight through the torso/shoulder on wide transitions!
    if 'hand_l' in out and abs(a.get('hand_l', (0, 0, 0))[1] - b.get('hand_l', (0, 0, 0))[1]) > 0.35:
        hl = out['hand_l']
        out['hand_l'] = (hl[0] + 0.16 * math.sin(t * math.pi), hl[1], hl[2])
    if 'hand_r' in out and abs(a.get('hand_r', (0, 0, 0))[1] - b.get('hand_r', (0, 0, 0))[1]) > 0.45:
        hr = out['hand_r']
        out['hand_r'] = (hr[0] - 0.14 * math.sin(t * math.pi), hr[1], hr[2])
    return out


# ==============================================================================
# Continuous Frame-by-Frame Animations (14 Fluid Combat & Locomotion Clips)
# ==============================================================================

def _eval_idle(s, u):
    """60 frames (2.0s) silky breathing samurai guard with subtle weight shift & flowing scarf."""
    ph = 2.0 * math.pi * u
    b = math.sin(ph)
    b_lag = math.sin(ph - 0.65)     # arms & blade lag slightly behind chest breathing!
    sway = math.sin(ph * 0.5) * 0.0  # keep periodic over 1 cycle: use cos(ph)
    sway = math.cos(ph)

    d = dict(IDLE_BASE)
    d['hips_off'] = (0.008 * sway, 0.02 + 0.006 * b, -0.095 + 0.016 * b)
    d['hips_rot'] = (8.0 - 1.2 * b, 1.0 * sway, -24.0 + 1.5 * sway)
    d['spine_rot'] = (8.0 + 1.8 * b, -0.8 * sway, -4.0)
    d['chest_rot'] = (6.0 + 2.4 * b, -0.8 * sway, 8.0 - 1.5 * sway)
    d['neck_rot'] = (-8.0 - 1.2 * b, 0.0, 8.0)
    d['head_rot'] = (-8.0 - 2.0 * b, 0.5 * sway, 12.0 + 1.0 * sway)
    d['hand_r'] = (-0.26 + 0.008 * sway, -0.22 + 0.010 * b_lag, 1.02 + 0.022 * b_lag)
    d['blade_dir'] = (0.28 + 0.02 * sway, -0.86, 0.42 + 0.035 * b_lag)
    d['hand_l'] = (0.14 - 0.008 * sway, -0.36 - 0.010 * b_lag, 1.18 + 0.020 * b_lag)
    d['scarf_z'] = -0.40 + 0.05 * b
    d['scarf_x'] = 0.14 + 0.06 * sway
    d['scarf_amp'] = 0.13
    d['scarf_ph'] = ph * 2.0
    _apply_pose_dict(s, d)


def _eval_run(s, u):
    """
    24 frames (0.8s) TRUE FORWARD BIOMECHANICAL CYBER-SAMURAI SPRINT!
    Front = -Y, Back = +Y:
      - Ground Stance [0.00..0.46]: Foot plants in FRONT (-0.38) and pushes straight BACKWARD (+0.44) on floor!
      - Air Swing    [0.46..1.00]: Heel kicks UP off back, knee drives HIGH forward, swings cleanly to front!
    """
    ph = 2.0 * math.pi * u

    # Double-frequency vertical bounce: lowest during stance absorption, highest at push-off flight
    bounce = math.cos(4.0 * math.pi * (u - 0.40))
    # Pelvis & torso counter-twist synchronized with leg stride (u=0 -> Left foot forward, Right back)
    stride_cos = math.cos(ph)
    stride_sin = math.sin(ph)

    s.set_spine(
        hips_offset=(0.018 * stride_cos, -0.04 + 0.025 * bounce, -0.145 + 0.052 * bounce),
        hips_rot=(27.0 + 2.5 * bounce, -4.5 * stride_cos, -14.0 * stride_cos),
        spine_rot=(11.0, 2.5 * stride_cos, 6.0 * stride_cos),
        chest_rot=(10.0 - 2.0 * bounce, 3.5 * stride_cos, 16.0 * stride_cos),
        neck_rot=(-18.0, -1.5 * stride_cos, -4.0 * stride_cos),
        head_rot=(-24.0 + 1.5 * bounce, 0.0, -6.0 * stride_cos),
    )

    def run_leg(side, phase_u):
        p = phase_u % 1.0
        sign = 1.0 if side == 'L' else -1.0
        stance_end = 0.46

        if p <= stance_end:
            # GROUND STANCE: foot moves smoothly BACKWARD from front (-0.38) to back (+0.44)!
            st = p / stance_end
            fy = _lerp(-0.38, 0.44, st)
            # Keep ankle planted steadily on floor, lifting heel smoothly only at late toe-off
            if st < 0.72:
                fz = 0.105
                fp = _lerp(-14.0, 2.0, st / 0.72)
                tp = 0.0
            else:
                k = _smoothstep((st - 0.72) / 0.28)
                fz = _lerp(0.105, 0.155, k)
                fp = _lerp(2.0, 34.0, k)     # heel rises as ankle plantarflexes for push-off!
                tp = _lerp(0.0, -30.0, k)    # toes bend flat against floor
        else:
            # AIR SWING: foot lifts smoothly off toe-off, tucks heel, drives knee forward, lands softly at z=0.105!
            sw = (p - stance_end) / (1.0 - stance_end)
            fy = _lerp(0.44, -0.38, _smootherstep(sw))
            # C1-continuous lift curve starting at push-off height (0.155) and landing gently at 0.105!
            base_z = _lerp(0.155, 0.105, _smootherstep(sw))
            arc = math.sin(math.pi * sw) ** 1.35
            tuck_boost = 0.07 * (math.sin(math.pi * min(1.0, sw / 0.72)) ** 1.5)
            fz = base_z + 0.25 * arc + tuck_boost
            if sw < 0.35:
                fp = _lerp(34.0, 42.0, _smoothstep(sw / 0.35))
            else:
                fp = _lerp(42.0, -14.0, _smootherstep((sw - 0.35) / 0.65))
            # Smoothly relax toe extension over early swing instead of snapping at sw=0!
            tp = _lerp(-30.0, 0.0, _smoothstep(min(1.0, sw / 0.25)))

        # Knee tracks straight forward with tiny outward athletic alignment
        s.set_leg_ik(
            side,
            (sign * 0.12, fy, fz),
            knee_pole=(sign * 0.14, -1.0, 0.28),
            foot_pitch=fp,
            foot_yaw=sign * 4.0,
            toe_pitch=tp,
        )

    run_leg('L', u)
    run_leg('R', u + 0.5)

    # Right arm sweeps katana aerodynamically back-right with natural shoulder-bob lag
    s.set_arm_ik(
        'R',
        (-0.34, 0.30 - 0.06 * stride_cos, 0.96 + 0.045 * bounce),
        elbow_pole=(-0.85, 0.35, 0.35),
        hand_dir=(-0.18, 0.94, -0.22),
        hand_up=(0.0, 0.2, 1.0),
        finger_curl=84.0,
    )
    s.aim_katana(
        blade_dir=(-0.20, 0.96, 0.16 + 0.05 * math.sin(ph * 2.0 - 0.6)),
        edge_dir=(0.0, 0.12, -1.0),
    )

    # Left arm pumps cleanly forward/back beside ribs (natural athletic runner swing, no chicken-wing!)
    arm_swing = math.cos(ph - 0.15)
    s.set_arm_ik(
        'L',
        (0.24, 0.22 * arm_swing - 0.10, 1.02 + 0.09 * (-arm_swing) + 0.03 * bounce),
        elbow_pole=(0.18, 0.88, -0.45),
        finger_curl=58.0,
    )

    # Continuous cyclic wind-stream scarf trailing cleanly behind!
    s.set_scarf(elev_z=0.06 + 0.04 * bounce, wind_x=-0.10 * stride_cos, wave_amp=0.20, phase=ph * 2.0)
    s.auto_tassets_and_scabbard(extra_flare=24.0, scabbard_pitch=14.0 + 3.0 * bounce, scabbard_yaw=-8.0)


def _eval_jump(s, u):
    """24 frames: explosive upward crouch-launch -> tucked airborne apex -> ready transition."""
    # u 0..0.22: quick takeoff spring; 0.22..1.0: soaring athletic knee tuck!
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
    # Front knee snaps cleanly up high, rear leg stretches down then bends stylishly
    s.set_leg_ik('L', (0.16, _lerp(-0.18, -0.28, tuck), _lerp(0.12, 0.46, tuck)),
                 knee_pole=(0.24, -1.0, 0.45), foot_pitch=_lerp(18.0, 38.0, tuck))
    s.set_leg_ik('R', (-0.18, _lerp(0.18, 0.30, tuck), _lerp(0.105, 0.22, tuck)),
                 knee_pole=(-0.25, -0.9, 0.22), foot_pitch=_lerp(28.0, 44.0, tuck))

    s.set_arm_ik('R', _lerp3((-0.26, -0.20, 0.96), (-0.34, 0.16, 1.24), tuck),
                 elbow_pole=(-0.85, 0.55, -0.25), finger_curl=84.0)
    s.aim_katana(_slerp_dir((0.28, -0.86, 0.42), (-0.42, 0.68, 0.60), tuck),
                 edge_dir=(0.2, -0.6, -0.75))

    s.set_arm_ik('L', _lerp3((0.16, -0.32, 1.12), (0.28, -0.34, 1.38), tuck),
                 elbow_pole=(0.82, 0.40, -0.40), finger_curl=26.0)

    s.set_scarf(elev_z=_lerp(-0.30, -0.82, tuck), wind_x=0.14, wave_amp=0.16, phase=u * 5.0)
    s.auto_tassets_and_scabbard(extra_flare=26.0, scabbard_pitch=16.0)


def _eval_fall(s, u):
    """24 frames seamless airborne fall loop with billowing upward scarf & landing poise."""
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
    s.set_leg_ik('L', (0.16, -0.24, 0.30 + 0.025 * fl), knee_pole=(0.25, -1.0, 0.35), foot_pitch=24.0 + 4.0 * fl)
    s.set_leg_ik('R', (-0.19, 0.24, 0.24 - 0.025 * fl), knee_pole=(-0.28, -0.9, 0.25), foot_pitch=30.0 - 4.0 * fl)
    s.set_arm_ik('R', (-0.30, 0.04, 1.24 + 0.03 * fl), elbow_pole=(-0.85, 0.50, -0.25), finger_curl=84.0)
    s.aim_katana((0.42, -0.78, 0.46 + 0.04 * fl), edge_dir=(0.2, -0.6, -0.75))
    s.set_arm_ik('L', (0.28, -0.32, 1.38 + 0.03 * math.cos(ph)), elbow_pole=(0.82, 0.4, -0.4), finger_curl=24.0)
    s.set_scarf(elev_z=0.72 + 0.06 * fl, wind_x=-0.16, wave_amp=0.22, phase=ph * 2.0)
    s.auto_tassets_and_scabbard(extra_flare=24.0, scabbard_pitch=16.0)


def _eval_jab1(s, u):
    """
    26 frames (0.87s): Full fluid horizontal katana slash with genuine circular arc!
      0.00..0.24: Coiled right-side anticipation (weight shifts back, torso winds right)
      0.24..0.52: Explosive kinetic whip (hips -> chest -> arm carving true 160° horizontal arc!)
      0.52..0.72: Follow-through recoil & blade settle on left flank
      0.72..1.00: Smooth grounded recovery back to Idle stance
    """
    if u < 0.24:
        k = _smootherstep(u / 0.24)
        wind = dict(
            hips_off=(0.02, 0.05, -0.14),
            hips_rot=(14.0, -3.0, -44.0),
            spine_rot=(8.0, -2.0, -14.0),
            chest_rot=(8.0, -4.0, -22.0),
            neck_rot=(-8.0, 0.0, 32.0),
            head_rot=(-8.0, 0.0, 38.0),
            foot_l=(0.17, -0.24, 0.105),
            foot_r=(-0.23, 0.26, 0.105),
            hand_r=_arc_pos((-0.02, -0.12, 1.14), 0.46, math.radians(-115), 'horiz', -0.04),
            elbow_r=(-0.85, 0.55, -0.25),
            blade_dir=(-0.72, 0.56, 0.40),
            edge_dir=(0.45, -0.85, -0.22),
            hand_l=(0.14, -0.34, 1.14),
            elbow_l=(0.82, 0.42, -0.50),
            scarf_z=-0.22, scarf_x=-0.34, scarf_amp=0.14, scarf_ph=u * 6.0, tasset=18.0,
        )
        _apply_pose_dict(s, _blend_pose(IDLE_BASE, wind, k))
    elif u < 0.54:
        # True circular slash whip with hips leading chest by ~12% phase!
        raw = (u - 0.24) / 0.30
        k_hips = _ease_out_cubic(min(1.0, raw * 1.18))
        k_arm = _smootherstep(raw)
        k_blade = _ease_out_cubic(raw)

        # Circular arc sweeping from -115° (right rear) through 0° (straight front!) to +78° (left follow-through)
        ang = math.radians(_lerp(-115.0, 78.0, k_arm))
        hand_r = _arc_pos((0.02, -0.12, 1.12), _lerp(0.46, 0.50, math.sin(raw * math.pi)), ang, 'horiz', -0.05)

        # Blade tangentially leads the arc so the glowing edge slices cleanly through the air!
        b_ang = math.radians(_lerp(-130.0, 102.0, k_blade))
        blade_dir = (math.sin(b_ang), -math.cos(b_ang), _lerp(0.32, 0.14, k_blade))
        edge_dir = (math.cos(b_ang), math.sin(b_ang), -0.18)

        d = dict(
            hips_off=(_lerp(0.02, -0.02, k_hips), _lerp(0.05, -0.14, k_hips), _lerp(-0.14, -0.175, math.sin(raw * math.pi * 0.7))),
            hips_rot=(_lerp(14.0, 22.0, k_hips), _lerp(-3.0, 4.0, k_hips), _lerp(-44.0, 32.0, k_hips)),
            spine_rot=(10.0, _lerp(-2.0, 3.0, k_arm), _lerp(-14.0, 16.0, k_arm)),
            chest_rot=(10.0, _lerp(-4.0, 5.0, k_arm), _lerp(-22.0, 26.0, k_arm)),
            neck_rot=(-12.0, 0.0, _lerp(32.0, -28.0, k_arm)),
            head_rot=(-14.0, 0.0, _lerp(38.0, -34.0, k_arm)),
            # Front foot steps smoothly forward along the floor during the slash!
            foot_l=(0.17, _lerp(-0.24, -0.44, k_hips), 0.105 + 0.04 * math.sin(k_hips * math.pi)),
            foot_r=(-0.23, 0.26, 0.105),
            fp_r=_lerp(0.0, 16.0, k_hips),
            tp_r=_lerp(0.0, -16.0, k_hips),
            hand_r=hand_r,
            elbow_r=_lerp3((-0.85, 0.55, -0.25), (-0.15, -0.35, -0.88), k_arm),
            blade_dir=blade_dir,
            edge_dir=edge_dir,
            hand_l=_lerp3((0.14, -0.34, 1.14), (0.38, 0.14, 1.06), k_arm),
            elbow_l=_lerp3((0.82, 0.42, -0.50), (0.85, 0.62, -0.20), k_arm),
            scarf_z=_lerp(-0.22, 0.14, k_arm),
            scarf_x=_lerp(-0.34, 0.58, k_blade),
            scarf_amp=0.22,
            scarf_ph=u * 10.0,
            tasset=22.0,
        )
        _apply_pose_dict(s, d)
    elif u < 0.74:
        # Subtle follow-through overshoot + weighted deceleration settle
        k = _ease_out_cubic((u - 0.54) / 0.20)
        b_ang = math.radians(_lerp(102.0, 114.0, k))
        end_p = dict(
            hips_off=(-0.02, -0.14, -0.155),
            hips_rot=(20.0, 3.0, _lerp(32.0, 38.0, k)),
            spine_rot=(9.0, 2.5, _lerp(16.0, 18.0, k)),
            chest_rot=(8.0, 4.0, _lerp(26.0, 28.0, k)),
            neck_rot=(-11.0, 0.0, -30.0),
            head_rot=(-13.0, 0.0, -34.0),
            foot_l=(0.17, -0.44, 0.105),
            foot_r=(-0.23, 0.26, 0.105),
            fp_r=14.0, tp_r=-14.0,
            hand_r=_arc_pos((0.02, -0.12, 1.10), 0.46, math.radians(_lerp(78.0, 88.0, k)), 'horiz', -0.04),
            elbow_r=(-0.10, -0.38, -0.88),
            blade_dir=(math.sin(b_ang), -math.cos(b_ang), 0.16),
            edge_dir=(math.cos(b_ang), math.sin(b_ang), -0.20),
            hand_l=(0.38, 0.16, 1.04),
            elbow_l=(0.85, 0.62, -0.20),
            scarf_z=_lerp(0.14, -0.14, k),
            scarf_x=_lerp(0.58, 0.45, k),
            scarf_amp=0.16, scarf_ph=u * 10.0, tasset=20.0,
        )
        _apply_pose_dict(s, end_p)
    else:
        # Smooth organic step back into Idle guard
        k = _smootherstep((u - 0.74) / 0.26)
        b_ang = math.radians(114.0)
        end_p = dict(
            hips_off=(-0.02, -0.14, -0.155),
            hips_rot=(20.0, 3.0, 38.0),
            spine_rot=(9.0, 2.5, 18.0),
            chest_rot=(8.0, 4.0, 28.0),
            neck_rot=(-11.0, 0.0, -30.0),
            head_rot=(-13.0, 0.0, -34.0),
            foot_l=(0.17, -0.44, 0.105),
            foot_r=(-0.23, 0.26, 0.105),
            fp_r=14.0, tp_r=-14.0,
            hand_r=_arc_pos((0.02, -0.12, 1.10), 0.46, math.radians(88.0), 'horiz', -0.04),
            elbow_r=(-0.10, -0.38, -0.88),
            blade_dir=(math.sin(b_ang), -math.cos(b_ang), 0.16),
            edge_dir=(math.cos(b_ang), math.sin(b_ang), -0.20),
            hand_l=(0.38, 0.16, 1.04),
            elbow_l=(0.85, 0.62, -0.20),
            scarf_z=-0.14, scarf_x=0.45, scarf_amp=0.15, scarf_ph=u * 10.0, tasset=20.0,
        )
        blended = _blend_pose(end_p, IDLE_BASE, k)
        # Small foot lift while stepping back cleanly
        fl = blended['foot_l']
        blended['foot_l'] = (fl[0], fl[1], 0.105 + 0.05 * math.sin(k * math.pi))
        blended['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, blended)


def _eval_jab2(s, u):
    """
    28 frames (0.93s): Flowing low-left to high-right reverse diagonal rising slash!
    Carves a wide 3D diagonal arc from knee-height left up over the right shoulder!
    """
    low_coil = dict(
        hips_off=(0.02, -0.08, -0.21),
        hips_rot=(24.0, 4.0, 34.0),
        spine_rot=(10.0, 4.0, 14.0),
        chest_rot=(10.0, 5.0, 20.0),
        neck_rot=(-14.0, 0.0, -28.0),
        head_rot=(-16.0, 0.0, -32.0),
        foot_l=(0.17, -0.38, 0.105),
        foot_r=(-0.22, 0.26, 0.105),
        hand_r=(0.30, -0.32, 0.80),
        elbow_r=(-0.18, -0.25, -0.92),
        blade_dir=(0.78, -0.22, -0.58),
        edge_dir=(-0.35, -0.82, 0.44),
        hand_l=(0.36, 0.08, 1.02),
        elbow_l=(0.82, 0.58, -0.28),
        scarf_z=-0.22, scarf_x=0.38, scarf_amp=0.15, scarf_ph=u * 8.0, tasset=22.0,
    )
    high_fin = dict(
        hips_off=(-0.02, -0.10, -0.05),
        hips_rot=(4.0, -6.0, -34.0),
        spine_rot=(-4.0, -4.0, -14.0),
        chest_rot=(-8.0, -6.0, -22.0),
        neck_rot=(4.0, 0.0, 28.0),
        head_rot=(4.0, 0.0, 32.0),
        foot_l=(0.16, -0.36, 0.105),
        foot_r=(-0.21, 0.24, 0.105),
        hand_r=(-0.36, -0.32, 1.58),
        elbow_r=(-0.86, 0.22, -0.45),
        blade_dir=(-0.64, -0.28, 0.72),
        edge_dir=(-0.45, -0.78, -0.42),
        hand_l=(0.28, -0.16, 1.00),
        elbow_l=(0.80, 0.50, -0.38),
        scarf_z=-0.04, scarf_x=-0.52, scarf_amp=0.22, scarf_ph=u * 8.0, tasset=18.0,
    )

    if u < 0.26:
        k = _smootherstep(u / 0.26)
        p = _blend_pose(IDLE_BASE, low_coil, k)
        p['foot_l'] = (p['foot_l'][0], p['foot_l'][1], 0.105 + 0.03 * math.sin(k * math.pi))
        _apply_pose_dict(s, p)
    elif u < 0.62:
        raw = (u - 0.26) / 0.36
        k = _smootherstep(raw)
        p = _blend_pose(low_coil, high_fin, k)
        # Push hand outward along a sweeping front diagonal arc so blade never clips chest!
        arc_out = math.sin(k * math.pi)
        hr = p['hand_r']
        p['hand_r'] = (hr[0], hr[1] - 0.24 * arc_out, hr[2] + 0.06 * arc_out)
        # Mid-slash blade sweeps cleanly straight forward-up!
        if k < 0.5:
            p['blade_dir'] = tuple(_slerp_dir(low_coil['blade_dir'], (0.05, -0.95, 0.30), k * 2.0))
        else:
            p['blade_dir'] = tuple(_slerp_dir((0.05, -0.95, 0.30), high_fin['blade_dir'], (k - 0.5) * 2.0))
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)
    elif u < 0.76:
        # Hold high poise with slight breath lift
        k = _ease_out_cubic((u - 0.62) / 0.14)
        p = dict(high_fin)
        p['hips_off'] = (-0.02, -0.10, -0.05 + 0.015 * math.sin(k * math.pi))
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)
    else:
        k = _smootherstep((u - 0.76) / 0.24)
        p = _blend_pose(high_fin, IDLE_BASE, k)
        p['foot_l'] = (p['foot_l'][0], p['foot_l'][1], 0.105 + 0.04 * math.sin(k * math.pi))
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)


def _eval_jab3(s, u):
    """
    34 frames (1.13s): Dramatic coiled samurai draw -> explosive full-body piercing thrust lunge!
    """
    coil = dict(
        hips_off=(0.0, 0.14, -0.16),
        hips_rot=(16.0, -4.0, -50.0),
        spine_rot=(8.0, 0.0, -14.0),
        chest_rot=(6.0, 0.0, -20.0),
        neck_rot=(-10.0, 0.0, 38.0),
        head_rot=(-12.0, 0.0, 42.0),
        foot_l=(0.16, -0.20, 0.105),
        foot_r=(-0.22, 0.34, 0.105),
        hand_r=(-0.26, 0.20, 1.04),
        elbow_r=(-0.78, 0.65, -0.25),
        blade_dir=(0.04, -0.99, 0.06),
        edge_dir=(0.0, -0.06, -1.0),
        hand_l=(0.04, -0.34, 1.14),
        elbow_l=(0.85, 0.30, -0.45),
        scarf_z=-0.30, scarf_x=-0.28, scarf_amp=0.14, scarf_ph=u * 8.0, tasset=20.0,
    )
    thrust = dict(
        hips_off=(0.0, -0.28, -0.24),
        hips_rot=(35.0, 0.0, -34.0),
        spine_rot=(12.0, 0.0, -10.0),
        chest_rot=(10.0, 0.0, -14.0),
        neck_rot=(-22.0, 0.0, 26.0),
        head_rot=(-28.0, 0.0, 30.0),
        foot_l=(0.16, -0.64, 0.105),
        foot_r=(-0.22, 0.38, 0.105),
        fp_r=24.0, tp_r=-24.0,
        hand_r=(-0.08, -0.82, 1.04),
        elbow_r=(-0.85, 0.20, -0.45),
        blade_dir=(0.02, -0.998, 0.03),
        edge_dir=(0.0, -0.04, -1.0),
        hand_l=(0.40, 0.26, 1.14),
        elbow_l=(0.85, 0.55, 0.22),
        scarf_z=0.20, scarf_x=0.12, scarf_amp=0.26, scarf_ph=u * 12.0, tasset=28.0, scab_p=18.0,
    )

    if u < 0.28:
        k = _smootherstep(u / 0.28)
        p = _blend_pose(IDLE_BASE, coil, k)
        p['foot_r'] = (p['foot_r'][0], p['foot_r'][1], 0.105 + 0.03 * math.sin(k * math.pi))
        _apply_pose_dict(s, p)
    elif u < 0.50:
        # Blazing explosive lunge step + razor-straight thrust!
        k = _ease_out_cubic((u - 0.28) / 0.22)
        p = _blend_pose(coil, thrust, k)
        p['foot_l'] = (p['foot_l'][0], p['foot_l'][1], 0.105 + 0.07 * math.sin(k * math.pi))
        p['scarf_ph'] = u * 12.0
        _apply_pose_dict(s, p)
    elif u < 0.72:
        # Impact extension hold with subtle kinetic vibration settle
        k = (u - 0.50) / 0.22
        vib = 0.015 * math.sin(k * math.pi * 2.0) * (1.0 - k)
        p = dict(thrust)
        p['hips_off'] = (0.0, -0.28 - vib, -0.24)
        p['hand_r'] = (-0.08, -0.82 - vib * 1.4, 1.04)
        p['scarf_z'] = _lerp(0.20, -0.10, k)
        p['scarf_ph'] = u * 12.0
        _apply_pose_dict(s, p)
    else:
        k = _smootherstep((u - 0.72) / 0.28)
        p = _blend_pose(thrust, IDLE_BASE, k)
        p['foot_l'] = (p['foot_l'][0], p['foot_l'][1], 0.105 + 0.06 * math.sin(k * math.pi))
        p['scarf_ph'] = u * 12.0
        _apply_pose_dict(s, p)


def _eval_up_slash(s, u):
    """32 frames (1.07s): Deep crouch coil -> soaring moon-launcher vertical uppercut -> soft land."""
    crouch = dict(
        hips_off=(0.0, 0.02, -0.26),
        hips_rot=(32.0, 0.0, -28.0),
        spine_rot=(12.0, 0.0, -10.0),
        chest_rot=(12.0, 0.0, -14.0),
        neck_rot=(-18.0, 0.0, 20.0),
        head_rot=(-22.0, 0.0, 24.0),
        foot_l=(0.18, -0.26, 0.105),
        foot_r=(-0.22, 0.22, 0.105),
        hand_r=(-0.30, -0.18, 0.62),
        elbow_r=(-0.85, 0.45, -0.20),
        blade_dir=(-0.22, -0.84, -0.50),
        edge_dir=(0.0, -0.50, 0.86),
        hand_l=(0.26, -0.22, 0.80),
        elbow_l=(0.80, 0.50, -0.30),
        scarf_z=-0.36, scarf_x=0.06, scarf_amp=0.14, scarf_ph=u * 8.0, tasset=26.0,
    )
    apex = dict(
        hips_off=(0.0, -0.06, 0.18),
        hips_rot=(-16.0, 4.0, 24.0),
        spine_rot=(-10.0, 4.0, 12.0),
        chest_rot=(-12.0, 4.0, 18.0),
        neck_rot=(8.0, 0.0, -22.0),
        head_rot=(10.0, 0.0, -26.0),
        foot_l=(0.18, -0.30, 0.44),
        foot_r=(-0.18, 0.16, 0.18),
        fp_l=32.0, fp_r=36.0,
        hand_r=(0.02, -0.28, 1.90),
        elbow_r=(-0.55, -0.55, 0.30),
        blade_dir=(0.10, -0.22, 0.96),
        edge_dir=(0.0, -0.96, -0.22),
        hand_l=(0.34, 0.12, 1.18),
        elbow_l=(0.80, 0.60, -0.30),
        scarf_z=-0.70, scarf_x=0.35, scarf_amp=0.22, scarf_ph=u * 10.0, tasset=26.0, scab_p=16.0,
    )

    if u < 0.24:
        k = _smootherstep(u / 0.24)
        _apply_pose_dict(s, _blend_pose(IDLE_BASE, crouch, k))
    elif u < 0.54:
        raw = (u - 0.24) / 0.30
        k = _ease_out_cubic(raw)
        p = _blend_pose(crouch, apex, k)
        # Sweep hand forward along a crisp vertical moon crescent!
        ang = math.radians(_lerp(-42.0, 86.0, k))
        p['hand_r'] = _arc_pos((-0.10, -0.10, 1.24), 0.62, ang, 'vert_front', 0.10)
        b_ang = math.radians(_lerp(-35.0, 100.0, k))
        p['blade_dir'] = (0.08 * math.sin(b_ang), -math.cos(b_ang), math.sin(b_ang))
        p['edge_dir'] = (0.0, -math.sin(b_ang), -math.cos(b_ang))
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)
    elif u < 0.72:
        k = (u - 0.54) / 0.18
        p = dict(apex)
        p['hips_off'] = (0.0, -0.06, _lerp(0.18, 0.10, _smoothstep(k)))
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)
    else:
        # Soft absorbing landing back into Idle
        k = _smootherstep((u - 0.72) / 0.28)
        p = _blend_pose(apex, IDLE_BASE, k)
        # Little knee-absorb dip upon landing!
        dip = -0.08 * math.sin(k * math.pi)
        ho = p['hips_off']
        p['hips_off'] = (ho[0], ho[1], ho[2] + dip)
        p['foot_l'] = (p['foot_l'][0], p['foot_l'][1], max(0.105, p['foot_l'][2]))
        p['foot_r'] = (p['foot_r'][0], p['foot_r'][1], max(0.105, p['foot_r'][2]))
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)


def _eval_iai_dash(s, u):
    """
    38 frames (1.27s): Signature 4-beat Cyber-Samurai Iaijutsu Dash Slash!
      0.00..0.28: Predatory ultra-low crouch, hand draws to scabbard hilt on left hip
      0.28..0.38: Coiled breath tension hold (hair-trigger anticipation!)
      0.38..0.60: Blinding 210° horizontal draw-and-cut lunge with scarf snapping flat behind!
      0.60..0.76: Cool samurai finish hold with subtle blade flourish
      0.76..1.00: Smooth grounded recovery to Idle
    """
    sheathe = dict(
        hips_off=(0.0, 0.02, -0.28),
        hips_rot=(36.0, 0.0, -26.0),
        spine_rot=(14.0, 0.0, -8.0),
        chest_rot=(14.0, 0.0, -10.0),
        neck_rot=(-26.0, 0.0, 18.0),
        head_rot=(-30.0, 0.0, 22.0),
        foot_l=(0.20, -0.32, 0.105),
        foot_r=(-0.24, 0.30, 0.105),
        fp_r=18.0, tp_r=-18.0,
        hand_r=(0.12, -0.14, 0.72),
        elbow_r=(-0.40, -0.60, -0.60),
        blade_dir=(0.22, 0.94, -0.24),
        edge_dir=(0.0, 0.20, 0.95),
        hand_l=(0.20, -0.02, 0.72),
        elbow_l=(0.85, 0.55, -0.25),
        scarf_z=-0.16, scarf_x=0.12, scarf_amp=0.12, scarf_ph=u * 6.0, tasset=26.0, scab_p=8.0, scab_y=-14.0,
    )
    dash_cut = dict(
        hips_off=(0.0, -0.26, -0.22),
        hips_rot=(40.0, -4.0, 28.0),
        spine_rot=(14.0, -4.0, 14.0),
        chest_rot=(12.0, -4.0, 20.0),
        neck_rot=(-24.0, 0.0, -26.0),
        head_rot=(-32.0, 0.0, -30.0),
        foot_l=(0.18, -0.60, 0.105),
        foot_r=(-0.22, 0.42, 0.16),
        fp_r=34.0,
        hand_r=(-0.54, -0.28, 0.96),
        elbow_r=(-0.85, 0.45, -0.35),
        blade_dir=(-0.78, -0.58, 0.20),
        edge_dir=(0.45, -0.82, -0.32),
        hand_l=(0.34, 0.12, 0.92),
        elbow_l=(0.85, 0.60, -0.20),
        scarf_z=0.24, scarf_x=0.34, scarf_amp=0.26, scarf_ph=u * 14.0, tasset=30.0, scab_p=22.0,
    )

    if u < 0.28:
        k = _smootherstep(u / 0.28)
        _apply_pose_dict(s, _blend_pose(IDLE_BASE, sheathe, k))
    elif u < 0.38:
        # Subtle predatory coil dip during tension hold
        k = (u - 0.28) / 0.10
        p = dict(sheathe)
        p['hips_off'] = (0.0, 0.02, -0.28 - 0.025 * math.sin(k * math.pi))
        p['scarf_ph'] = u * 8.0
        _apply_pose_dict(s, p)
    elif u < 0.60:
        # Blazing circular draw-slash sweeping from Left hip (+60°) across Front (0°) to wide Right (-108°)!
        raw = (u - 0.38) / 0.22
        k = _ease_out_cubic(raw)
        p = _blend_pose(sheathe, dash_cut, k)
        ang = math.radians(_lerp(62.0, -108.0, k))
        p['hand_r'] = _arc_pos((0.0, -0.18, 0.92), 0.56, ang, 'horiz', -0.06)
        b_ang = math.radians(_lerp(135.0, -125.0, k))
        p['blade_dir'] = (math.sin(b_ang), -math.cos(b_ang), _lerp(-0.18, 0.20, k))
        p['edge_dir'] = (-math.cos(b_ang), -math.sin(b_ang), -0.25)
        p['foot_l'] = (p['foot_l'][0], p['foot_l'][1], 0.105 + 0.06 * math.sin(k * math.pi))
        p['scarf_ph'] = u * 14.0
        _apply_pose_dict(s, p)
    elif u < 0.76:
        k = (u - 0.60) / 0.16
        p = dict(dash_cut)
        p['hips_off'] = (0.0, -0.26, _lerp(-0.22, -0.19, k))
        p['foot_r'] = (-0.22, 0.42, _lerp(0.16, 0.105, _smoothstep(k)))
        p['scarf_z'] = _lerp(0.24, -0.10, k)
        p['scarf_ph'] = u * 14.0
        _apply_pose_dict(s, p)
    else:
        k = _smootherstep((u - 0.76) / 0.24)
        p_end = dict(dash_cut)
        p_end['foot_r'] = (-0.22, 0.42, 0.105)
        p_end['scarf_z'] = -0.10
        p = _blend_pose(p_end, IDLE_BASE, k)
        p['foot_l'] = (p['foot_l'][0], p['foot_l'][1], 0.105 + 0.05 * math.sin(k * math.pi))
        p['scarf_ph'] = u * 14.0
        _apply_pose_dict(s, p)


def _eval_parry(s, u):
    """32 frames (1.07s): Crisp defensive blade snap-up -> braced breathing parry guard -> smooth return."""
    parry = dict(
        hips_off=(0.0, 0.04, -0.145),
        hips_rot=(12.0, 0.0, -18.0),
        spine_rot=(6.0, 0.0, -6.0),
        chest_rot=(6.0, 0.0, 10.0),
        neck_rot=(-10.0, 0.0, 6.0),
        head_rot=(-10.0, 0.0, 8.0),
        foot_l=(0.20, -0.28, 0.105),
        foot_r=(-0.24, 0.24, 0.105),
        fy_l=18.0, fy_r=-36.0,
        hand_r=(-0.16, -0.34, 1.06),
        elbow_r=(-0.85, 0.25, -0.65),
        blade_dir=(0.56, -0.24, 0.79),
        edge_dir=(-0.55, -0.80, 0.22),
        hand_l=(0.16, -0.30, 1.24),
        elbow_l=(0.85, 0.35, -0.50),
        curl_l=18.0,
        scarf_z=-0.18, scarf_x=0.22, scarf_amp=0.16, scarf_ph=u * 8.0, tasset=16.0,
    )
    if u < 0.22:
        k = _ease_out_cubic(u / 0.22)
        _apply_pose_dict(s, _blend_pose(IDLE_BASE, parry, k))
    elif u < 0.78:
        t = (u - 0.22) / 0.56
        pulse = math.sin(t * math.pi * 2.0)
        p = dict(parry)
        p['hips_off'] = (0.0, 0.04, -0.145 + 0.012 * pulse)
        p['hand_r'] = (-0.16, -0.34, 1.06 + 0.016 * pulse)
        p['hand_l'] = (0.16, -0.30, 1.24 + 0.014 * pulse)
        p['scarf_ph'] = u * 8.0
        _apply_pose_dict(s, p)
    else:
        k = _smootherstep((u - 0.78) / 0.22)
        _apply_pose_dict(s, _blend_pose(parry, IDLE_BASE, k))


def _eval_hitstun(s, u):
    """22 frames: Snappy impact snap-back -> staggered recovery -> regain balance."""
    recoil = dict(
        hips_off=(0.0, 0.14, -0.11),
        hips_rot=(-16.0, 6.0, 16.0),
        spine_rot=(-15.0, 4.0, 8.0),
        chest_rot=(-18.0, 4.0, 12.0),
        neck_rot=(-14.0, 0.0, -8.0),
        head_rot=(-20.0, 0.0, -10.0),
        foot_l=(0.17, -0.20, 0.105),
        foot_r=(-0.22, 0.26, 0.105),
        hand_r=(-0.46, -0.10, 1.26),
        elbow_r=(-0.85, 0.55, -0.30),
        blade_dir=(-0.60, -0.25, 0.75),
        edge_dir=(0.20, -0.90, -0.30),
        hand_l=(0.44, -0.12, 1.34),
        elbow_l=(0.85, 0.50, -0.30),
        curl_l=12.0,
        scarf_z=0.38, scarf_x=-0.38, scarf_amp=0.24, scarf_ph=u * 9.0, tasset=18.0,
    )
    if u < 0.22:
        k = _ease_out_cubic(u / 0.22)
        _apply_pose_dict(s, _blend_pose(IDLE_BASE, recoil, k))
    elif u < 0.55:
        k = (u - 0.22) / 0.33
        p = dict(recoil)
        p['hips_off'] = (0.0, 0.14 + 0.02 * math.sin(k * math.pi), -0.11 - 0.03 * k)
        p['scarf_ph'] = u * 9.0
        _apply_pose_dict(s, p)
    else:
        k = _smootherstep((u - 0.55) / 0.45)
        _apply_pose_dict(s, _blend_pose(recoil, IDLE_BASE, k))


def _eval_dodge_roll(s, u):
    """28 frames (0.93s): Smooth ninja/samurai forward combat evasive tumble & spring-up!"""
    # u 0..0.20: tuck low; 0.20..0.78: 360° smooth forward tuck roll; 0.78..1.00: crisp stand-up into Idle!
    if u < 0.18:
        k = _smootherstep(u / 0.18)
        tuck = dict(
            hips_off=(0.0, -0.04, -0.34),
            hips_rot=(58.0, 0.0, 0.0),
            spine_rot=(24.0, 0.0, 0.0),
            chest_rot=(22.0, 0.0, 0.0),
            neck_rot=(12.0, 0.0, 0.0),
            head_rot=(16.0, 0.0, 0.0),
            foot_l=(0.16, -0.22, 0.105),
            foot_r=(-0.18, 0.22, 0.105),
            hand_r=(-0.34, -0.16, 0.72),
            elbow_r=(-0.85, 0.5, -0.2),
            blade_dir=(-0.2, 0.9, 0.3),
            edge_dir=(0.0, 0.2, -1.0),
            hand_l=(0.24, -0.34, 0.66),
            elbow_l=(0.8, 0.4, -0.4),
            scarf_z=0.10, scarf_x=0.15, scarf_amp=0.20, scarf_ph=u * 8.0, tasset=28.0,
        )
        _apply_pose_dict(s, _blend_pose(IDLE_BASE, tuck, k))
    elif u < 0.78:
        r = (u - 0.18) / 0.60
        spin_deg = _smootherstep(r) * 360.0
        rad = math.radians(spin_deg)
        s.set_root_transform(pos=(0.0, 0.0, 0.52 * (1.0 - math.cos(rad))), rot=(spin_deg, 0.0, 0.0))
        s.set_spine(
            hips_offset=(0.0, 0.0, -0.36),
            hips_rot=(46.0, 0.0, 0.0),
            spine_rot=(24.0, 0.0, 0.0),
            chest_rot=(22.0, 0.0, 0.0),
            neck_rot=(14.0, 0.0, 0.0),
            head_rot=(16.0, 0.0, 0.0),
        )
        s.set_leg_ik('L', (0.16, -0.14, 0.26), knee_pole=(0.2, -1.0, 0.4), foot_pitch=30.0)
        s.set_leg_ik('R', (-0.16, -0.06, 0.24), knee_pole=(-0.2, -1.0, 0.4), foot_pitch=30.0)
        s.set_arm_ik('R', (-0.34, -0.14, 0.68), elbow_pole=(-0.85, 0.45, -0.25), finger_curl=84.0)
        s.aim_katana((-0.18, 0.92, 0.30), (0.0, 0.2, -1.0))
        s.set_arm_ik('L', (0.28, -0.26, 0.66), elbow_pole=(0.85, 0.45, -0.35), finger_curl=65.0)
        s.set_scarf(elev_z=0.15, wind_x=0.12, wave_amp=0.22, phase=u * 14.0)
        s.auto_tassets_and_scabbard(extra_flare=28.0)
    else:
        k = _smootherstep((u - 0.78) / 0.22)
        tuck_exit = dict(
            hips_off=(0.0, -0.04, -0.32),
            hips_rot=(44.0, 0.0, -14.0),
            spine_rot=(18.0, 0.0, -4.0),
            chest_rot=(14.0, 0.0, 4.0),
            neck_rot=(-14.0, 0.0, 6.0),
            head_rot=(-16.0, 0.0, 8.0),
            foot_l=(0.16, -0.26, 0.105),
            foot_r=(-0.20, 0.22, 0.105),
            hand_r=(-0.32, -0.14, 0.78),
            elbow_r=(-0.85, 0.5, -0.2),
            blade_dir=(-0.15, 0.85, 0.45),
            edge_dir=(0.0, 0.2, -1.0),
            hand_l=(0.22, -0.32, 0.84),
            elbow_l=(0.8, 0.4, -0.4),
            scarf_z=0.05, scarf_x=0.15, scarf_amp=0.18, scarf_ph=u * 14.0, tasset=24.0,
        )
        _apply_pose_dict(s, _blend_pose(tuck_exit, IDLE_BASE, k))


def _eval_aerial_spin(s, u):
    """24 frames: 360° airborne whirlwind blade slash (NeutralAir / SpecUp)!"""
    spin_deg = _smootherstep(u) * 360.0
    s.set_root_transform(pos=(0.0, 0.0, 0.06 * math.sin(u * math.pi)), rot=(0.0, 0.0, spin_deg))
    s.set_spine(
        hips_offset=(0.0, 0.0, 0.04),
        hips_rot=(14.0, 8.0, 0.0),
        spine_rot=(8.0, 4.0, 10.0),
        chest_rot=(8.0, 4.0, 14.0),
        neck_rot=(-10.0, 0.0, -12.0),
        head_rot=(-12.0, 0.0, -14.0),
    )
    s.set_leg_ik('L', (0.18, -0.24, 0.42), knee_pole=(0.3, -1.0, 0.4), foot_pitch=34.0)
    s.set_leg_ik('R', (-0.20, 0.26, 0.24), knee_pole=(-0.3, -0.9, 0.2), foot_pitch=36.0)
    # Extended horizontal whirlwind blade!
    s.set_arm_ik('R', (-0.54, -0.28, 1.18), elbow_pole=(-0.8, 0.4, -0.4), finger_curl=88.0)
    s.aim_katana((-0.82, -0.54, 0.14), (0.50, -0.82, -0.18))
    s.set_arm_ik('L', (0.42, 0.18, 1.24), elbow_pole=(0.8, 0.5, -0.3), finger_curl=35.0)
    s.set_scarf(elev_z=0.12, wind_x=-0.55, wave_amp=0.25, phase=u * 12.0)
    s.auto_tassets_and_scabbard(extra_flare=28.0)


def _eval_victory(s, u):
    """
    60 frames (2.0s): Full stylish samurai flourish -> calm heroic breathing shoulder-rest poise!
      0.00..0.38: Diagonal chiburi flourish flick cutting downward-right to shake energy off blade
      0.38..0.68: Smooth sweeping lift resting katana diagonally over right shoulder, left hand to scabbard
      0.68..1.00: Calm heroic breathing settle!
    """
    flick = dict(
        hips_off=(0.0, -0.04, -0.12),
        hips_rot=(10.0, -4.0, -34.0),
        spine_rot=(4.0, -2.0, -8.0),
        chest_rot=(2.0, -2.0, 6.0),
        neck_rot=(-4.0, 0.0, 14.0),
        head_rot=(-4.0, 0.0, 18.0),
        foot_l=(0.16, -0.20, 0.105),
        foot_r=(-0.20, 0.20, 0.105),
        hand_r=(-0.44, -0.22, 0.90),
        elbow_r=(-0.85, 0.45, -0.35),
        blade_dir=(-0.72, -0.52, -0.46),
        edge_dir=(0.45, -0.82, 0.32),
        hand_l=(0.24, -0.14, 1.04),
        elbow_l=(0.85, 0.45, -0.30),
        scarf_z=-0.20, scarf_x=-0.32, scarf_amp=0.18, scarf_ph=u * 10.0, tasset=14.0,
    )
    hero = dict(
        hips_off=(0.0, 0.0, -0.04),
        hips_rot=(2.0, -3.0, -28.0),
        spine_rot=(-2.0, -2.0, -4.0),
        chest_rot=(-4.0, 0.0, 10.0),
        neck_rot=(2.0, 0.0, 8.0),
        head_rot=(2.0, -4.0, 14.0),
        foot_l=(0.15, -0.14, 0.105),
        foot_r=(-0.18, 0.14, 0.105),
        fy_l=16.0, fy_r=-28.0,
        hand_r=(-0.28, -0.14, 1.36),
        elbow_r=(-0.90, 0.35, -0.45),
        blade_dir=(0.22, 0.78, 0.58),
        edge_dir=(0.0, -0.50, 0.85),
        hand_l=(0.21, -0.04, 0.96),
        elbow_l=(0.95, 0.35, -0.25),
        curl_l=62.0,
        scarf_z=-0.26, scarf_x=0.38, scarf_amp=0.18, scarf_ph=u * 10.0, tasset=10.0, scab_p=4.0,
    )

    if u < 0.34:
        k = _ease_out_cubic(u / 0.34)
        p = _blend_pose(IDLE_BASE, flick, k)
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)
    elif u < 0.68:
        k = _smootherstep((u - 0.34) / 0.34)
        p = _blend_pose(flick, hero, k)
        # Sweep sword gracefully outward-up over shoulder (zero helmet clipping!)
        arc = math.sin(k * math.pi)
        hr = p['hand_r']
        p['hand_r'] = (hr[0] - 0.14 * arc, hr[1] - 0.12 * arc, hr[2] + 0.10 * arc)
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)
    else:
        t = (u - 0.68) / 0.32
        b = math.sin(t * math.pi * 2.0)
        p = dict(hero)
        p['hips_off'] = (0.0, 0.0, -0.04 + 0.012 * b)
        p['hand_r'] = (-0.28, -0.14, 1.36 + 0.014 * b)
        p['scarf_ph'] = u * 10.0
        _apply_pose_dict(s, p)


# ==============================================================================
# Action Baking & NLA Registration (Blender 5.x Slotted Actions)
# ==============================================================================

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
    """
    Samples eval_fn(solver, u) at EVERY SINGLE FRAME from 1..num_frames+1 (30 FPS).
    For seamless loops (is_loop=True), frame (num_frames+1) duplicates u=0.0 so frame range 1..num_frames loops cleanly.
    """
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
            u = 1.0  # identical phase to 0.0 (2*pi wrap)
        solver.begin_pose()
        eval_fn(solver, u)
        solver.insert_keyframe(frame)

    frame_end = num_frames if is_loop else total_keys
    _finalize_action(arm_obj, act, frame_end, push_nla=True)
    return act


def build_all_animations(arm_obj):
    """Generates all 14 fluid dense-sampled skeletal Actions (30 FPS) for Ronin."""
    bpy.context.scene.render.fps = 30
    actions = {}

    specs = [
        ('Ronin_Idle',       _eval_idle,       60, True),
        ('Ronin_Run',        _eval_run,        24, True),
        ('Ronin_Jump',       _eval_jump,       24, False),
        ('Ronin_Fall',       _eval_fall,       24, True),
        ('Ronin_Jab1',       _eval_jab1,       26, False),
        ('Ronin_Jab2',       _eval_jab2,       28, False),
        ('Ronin_Jab3',       _eval_jab3,       34, False),
        ('Ronin_UpSlash',    _eval_up_slash,   32, False),
        ('Ronin_IaiDash',    _eval_iai_dash,   38, False),
        ('Ronin_Parry',      _eval_parry,      32, False),
        ('Ronin_Hitstun',    _eval_hitstun,    22, False),
        ('Ronin_DodgeRoll',  _eval_dodge_roll, 28, False),
        ('Ronin_AerialSpin', _eval_aerial_spin, 24, False),
        ('Ronin_Victory',    _eval_victory,    60, False),
    ]

    for name, fn, n_frames, is_loop in specs:
        actions[name] = _bake_dense_action(arm_obj, name, fn, n_frames, is_loop=is_loop)

    # Default to Ronin_Run active so user can immediately verify the fixed forward sprint!
    arm_obj.animation_data.action = actions['Ronin_Run']
    bpy.context.scene.frame_start = 1
    bpy.context.scene.frame_end = 24
    bpy.context.scene.frame_set(1)
    return actions
