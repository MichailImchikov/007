"""
fighter_rig.py - Parametrized Unity-ready Humanoid skeleton generator for Smash fighters.
Supports custom body width/bulk plus optional secondary bones (Cape, Scarf, Ribbons,
Articulated Wings, Spinning Halo, Orbiting Orbs, Tassets, and Dual Weapon_R + Weapon_L).
"""
import bpy
from mathutils import Vector


def get_skeleton_joints(
    width_scale=1.0,
    has_cape=False,
    has_scarf=False,
    has_ribbons=False,
    has_wings=False,
    has_halo=False,
    halo_back=False,
    has_orbs=False,
    has_weapon_l=False,
    has_tassets=True,
):
    w = width_scale
    j = {
        'Root': Vector((0.0, 0.0, 0.0)),
        'Hips': Vector((0.0, 0.0, 0.95)),
        'Spine': Vector((0.0, 0.005, 1.11)),
        'Chest': Vector((0.0, 0.01, 1.33)),
        'Neck': Vector((0.0, 0.005, 1.46)),
        'Head': Vector((0.0, 0.0, 1.535)),
        'HeadTop': Vector((0.0, 0.0, 1.78)),

        # Arms (A-pose, scaled cleanly with shoulder width)
        'Shoulder.L': Vector((0.072 * w, 0.01, 1.40)),
        'UpperArm.L': Vector((0.212 * w, 0.015, 1.395)),
        'LowerArm.L': Vector((0.212 * w + 0.215, 0.042, 1.215)),
        'Hand.L': Vector((0.212 * w + 0.408, -0.012, 1.055)),
        'Fingers.L': Vector((0.212 * w + 0.482, -0.025, 0.995)),
        'HandTip.L': Vector((0.212 * w + 0.548, -0.032, 0.945)),

        # Legs
        'UpperLeg.L': Vector((0.098 * w, 0.005, 0.92)),
        'LowerLeg.L': Vector((0.106 * w, -0.014, 0.51)),
        'Foot.L': Vector((0.112 * w, 0.018, 0.105)),
        'Toes.L': Vector((0.114 * w, -0.105, 0.028)),
        'ToeTip.L': Vector((0.115 * w, -0.175, 0.020)),
    }

    for key in list(j.keys()):
        if key.endswith('.L'):
            rkey = key[:-2] + '.R'
            v = j[key]
            j[rkey] = Vector((-v.x, v.y, v.z))

    # Right hand weapon socket centered inside palm
    palm_r = j['Hand.R'].lerp(j['Fingers.R'], 0.55) + Vector((0.0, -0.014, -0.018))
    j['Weapon_R'] = palm_r
    j['Weapon_R_Tip'] = palm_r + Vector((-0.04, -0.58, 0.12))

    if has_weapon_l:
        palm_l = j['Hand.L'].lerp(j['Fingers.L'], 0.55) + Vector((0.0, -0.014, -0.018))
        j['Weapon_L'] = palm_l
        j['Weapon_L_Tip'] = palm_l + Vector((0.04, -0.58, 0.12))

    if has_tassets:
        j['Tasset_F'] = Vector((0.0, -0.125 * w, 0.945))
        j['Tasset_F_End'] = Vector((0.0, -0.155 * w, 0.72))
        j['Tasset_B'] = Vector((0.0, 0.125 * w, 0.945))
        j['Tasset_B_End'] = Vector((0.0, 0.165 * w, 0.71))
        j['Tasset_L'] = Vector((0.160 * w, 0.0, 0.945))
        j['Tasset_L_End'] = Vector((0.190 * w, 0.0, 0.72))
        j['Tasset_R'] = Vector((-0.160 * w, 0.0, 0.945))
        j['Tasset_R_End'] = Vector((-0.190 * w, 0.0, 0.72))

    if has_scarf:
        j['Scarf_0'] = Vector((0.0, 0.115 * w, 1.44))
        j['Scarf_1'] = Vector((0.015, 0.25, 1.36))
        j['Scarf_2'] = Vector((0.035, 0.41, 1.25))
        j['Scarf_3'] = Vector((0.055, 0.57, 1.13))
        j['Scarf_4'] = Vector((0.070, 0.72, 1.02))
        j['Scarf_End'] = Vector((0.082, 0.88, 0.91))

    if has_cape:
        j['Cape_0'] = Vector((0.0, 0.135 * w, 1.42))
        j['Cape_1'] = Vector((0.0, 0.21, 1.16))
        j['Cape_2'] = Vector((0.0, 0.28, 0.88))
        j['Cape_3'] = Vector((0.0, 0.35, 0.58))
        j['Cape_4'] = Vector((0.0, 0.42, 0.30))
        j['Cape_End'] = Vector((0.0, 0.48, 0.12))

    if has_ribbons:
        for s, sign in [('L', 1.0), ('R', -1.0)]:
            j[f'Ribbon{s}_0'] = Vector((sign * 0.065, 0.11, 1.66))
            j[f'Ribbon{s}_1'] = Vector((sign * 0.10, 0.24, 1.56))
            j[f'Ribbon{s}_2'] = Vector((sign * 0.13, 0.38, 1.44))
            j[f'Ribbon{s}_3'] = Vector((sign * 0.15, 0.52, 1.32))
            j[f'Ribbon{s}_End'] = Vector((sign * 0.16, 0.66, 1.20))

    if has_wings:
        for s, sign in [('L', 1.0), ('R', -1.0)]:
            j[f'Wing{s}_0'] = Vector((sign * 0.12 * w, 0.145 * w, 1.36))
            j[f'Wing{s}_1'] = Vector((sign * (0.48 + 0.08 * w), 0.28, 1.52))
            j[f'Wing{s}_End'] = Vector((sign * (0.98 + 0.08 * w), 0.36, 1.36))

    if has_halo:
        if halo_back:
            j['Halo'] = Vector((0.0, 0.155, 1.67))
            j['Halo_End'] = Vector((0.0, 0.155, 1.85))
        else:
            j['Halo'] = Vector((0.0, 0.01, 1.86))
            j['Halo_End'] = Vector((0.0, 0.01, 1.98))

    if has_orbs:
        j['Orb_0'] = Vector((0.46, 0.14, 1.54))
        j['Orb_0_End'] = Vector((0.46, 0.14, 1.66))
        j['Orb_1'] = Vector((-0.46, 0.14, 1.54))
        j['Orb_1_End'] = Vector((-0.46, 0.14, 1.66))
        j['Orb_2'] = Vector((0.0, 0.36, 1.72))
        j['Orb_2_End'] = Vector((0.0, 0.36, 1.84))

    return j


def build_armature(name, joints, collection):
    arm_data = bpy.data.armatures.new(f'{name}_Armature_Data')
    arm_data.display_type = 'OCTAHEDRAL'
    arm_obj = bpy.data.objects.new(f'{name}_Armature', arm_data)
    collection.objects.link(arm_obj)

    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_data.edit_bones

    def add_bone(bname, head, tail, parent=None, connected=False, roll_target=None):
        b = eb.new(bname)
        b.head = Vector(head)
        b.tail = Vector(tail)
        if parent is not None:
            b.parent = eb[parent]
            b.use_connect = connected
        b.align_roll(Vector(roll_target if roll_target is not None else (0.0, -1.0, 0.0)))
        return b

    add_bone('Root', joints['Root'], joints['Root'] + Vector((0, 0, 0.20)), None, False, (0, -1, 0))
    add_bone('Hips', joints['Hips'], joints['Spine'], 'Root', False, (0, -1, 0))
    add_bone('Spine', joints['Spine'], joints['Chest'], 'Hips', True, (0, -1, 0))
    add_bone('Chest', joints['Chest'], joints['Neck'], 'Spine', True, (0, -1, 0))
    add_bone('Neck', joints['Neck'], joints['Head'], 'Chest', True, (0, -1, 0))
    add_bone('Head', joints['Head'], joints['HeadTop'], 'Neck', True, (0, -1, 0))

    for s in ('L', 'R'):
        add_bone(f'Shoulder.{s}', joints[f'Shoulder.{s}'], joints[f'UpperArm.{s}'], 'Chest', False, (0, -1, 0))
        add_bone(f'UpperArm.{s}', joints[f'UpperArm.{s}'], joints[f'LowerArm.{s}'], f'Shoulder.{s}', True, (0, -1, 0))
        add_bone(f'LowerArm.{s}', joints[f'LowerArm.{s}'], joints[f'Hand.{s}'], f'UpperArm.{s}', True, (0, -1, 0))
        add_bone(f'Hand.{s}', joints[f'Hand.{s}'], joints[f'Fingers.{s}'], f'LowerArm.{s}', True, (0, -1, 0))
        add_bone(f'Fingers.{s}', joints[f'Fingers.{s}'], joints[f'HandTip.{s}'], f'Hand.{s}', True, (0, -1, 0))

    add_bone('Weapon_R', joints['Weapon_R'], joints['Weapon_R_Tip'], 'Hand.R', False, (0, 0, 1))
    if 'Weapon_L' in joints:
        add_bone('Weapon_L', joints['Weapon_L'], joints['Weapon_L_Tip'], 'Hand.L', False, (0, 0, 1))

    for s in ('L', 'R'):
        add_bone(f'UpperLeg.{s}', joints[f'UpperLeg.{s}'], joints[f'LowerLeg.{s}'], 'Hips', False, (0, -1, 0))
        add_bone(f'LowerLeg.{s}', joints[f'LowerLeg.{s}'], joints[f'Foot.{s}'], f'UpperLeg.{s}', True, (0, -1, 0))
        add_bone(f'Foot.{s}', joints[f'Foot.{s}'], joints[f'Toes.{s}'], f'LowerLeg.{s}', True, (0, 0, 1))
        add_bone(f'Toes.{s}', joints[f'Toes.{s}'], joints[f'ToeTip.{s}'], f'Foot.{s}', True, (0, 0, 1))

    if 'Tasset_F' in joints:
        add_bone('Tasset_F', joints['Tasset_F'], joints['Tasset_F_End'], 'Hips', False, (0, -1, 0))
        add_bone('Tasset_B', joints['Tasset_B'], joints['Tasset_B_End'], 'Hips', False, (0, 1, 0))
        add_bone('Tasset_L', joints['Tasset_L'], joints['Tasset_L_End'], 'Hips', False, (1, 0, 0))
        add_bone('Tasset_R', joints['Tasset_R'], joints['Tasset_R_End'], 'Hips', False, (-1, 0, 0))

    if 'Scarf_0' in joints:
        add_bone('Scarf_0', joints['Scarf_0'], joints['Scarf_1'], 'Chest', False, (0, 0, 1))
        add_bone('Scarf_1', joints['Scarf_1'], joints['Scarf_2'], 'Scarf_0', True, (0, 0, 1))
        add_bone('Scarf_2', joints['Scarf_2'], joints['Scarf_3'], 'Scarf_1', True, (0, 0, 1))
        add_bone('Scarf_3', joints['Scarf_3'], joints['Scarf_4'], 'Scarf_2', True, (0, 0, 1))
        add_bone('Scarf_4', joints['Scarf_4'], joints['Scarf_End'], 'Scarf_3', True, (0, 0, 1))

    if 'Cape_0' in joints:
        add_bone('Cape_0', joints['Cape_0'], joints['Cape_1'], 'Chest', False, (0, 1, 0))
        add_bone('Cape_1', joints['Cape_1'], joints['Cape_2'], 'Cape_0', True, (0, 1, 0))
        add_bone('Cape_2', joints['Cape_2'], joints['Cape_3'], 'Cape_1', True, (0, 1, 0))
        add_bone('Cape_3', joints['Cape_3'], joints['Cape_4'], 'Cape_2', True, (0, 1, 0))
        add_bone('Cape_4', joints['Cape_4'], joints['Cape_End'], 'Cape_3', True, (0, 1, 0))

    if 'RibbonL_0' in joints:
        for s in ('L', 'R'):
            add_bone(f'Ribbon{s}_0', joints[f'Ribbon{s}_0'], joints[f'Ribbon{s}_1'], 'Head', False, (0, 0, 1))
            add_bone(f'Ribbon{s}_1', joints[f'Ribbon{s}_1'], joints[f'Ribbon{s}_2'], f'Ribbon{s}_0', True, (0, 0, 1))
            add_bone(f'Ribbon{s}_2', joints[f'Ribbon{s}_2'], joints[f'Ribbon{s}_3'], f'Ribbon{s}_1', True, (0, 0, 1))
            add_bone(f'Ribbon{s}_3', joints[f'Ribbon{s}_3'], joints[f'Ribbon{s}_End'], f'Ribbon{s}_2', True, (0, 0, 1))

    if 'WingL_0' in joints:
        for s in ('L', 'R'):
            add_bone(f'Wing{s}_0', joints[f'Wing{s}_0'], joints[f'Wing{s}_1'], 'Chest', False, (0, 0, 1))
            add_bone(f'Wing{s}_1', joints[f'Wing{s}_1'], joints[f'Wing{s}_End'], f'Wing{s}_0', True, (0, 0, 1))

    if 'Halo' in joints:
        add_bone('Halo', joints['Halo'], joints['Halo_End'], 'Head', False, (0, -1, 0))

    if 'Orb_0' in joints:
        for i in range(3):
            add_bone(f'Orb_{i}', joints[f'Orb_{i}'], joints[f'Orb_{i}_End'], 'Chest', False, (0, -1, 0))

    bpy.ops.object.mode_set(mode='OBJECT')
    for pb in arm_obj.pose.bones:
        pb.rotation_mode = 'QUATERNION'
    return arm_obj
