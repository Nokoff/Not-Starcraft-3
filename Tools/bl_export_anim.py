"""Import a rigged, animated Tripo GLB and export an FBX with its armature and every action as a take.
Faces the model toward Unity +Z, scales it to a target height and puts the feet at the origin by setting
the armature object's transform (bone keyframes are left alone). Saves textures as PNG.
Args: src.glb out_dir base_name height_m [rot_z_degrees]"""
import bpy, sys, math, mathutils, os
argv = sys.argv[sys.argv.index("--") + 1:]
src, out_dir, base, height = argv[0], argv[1], argv[2], float(argv[3])
rot_z = float(argv[4]) if len(argv) > 4 else 90.0
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)

arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH' and o.parent == arm]
for o in list(bpy.context.scene.objects):
    if o != arm and o not in meshes: bpy.data.objects.remove(o)

# Rest-pose bounds of the skinned mesh in world space.
bpy.context.scene.frame_set(0)
arm.animation_data.action = None if arm.animation_data else None
for pb in arm.pose.bones: pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
bpy.context.view_layer.update()
pts = [m.matrix_world @ mathutils.Vector(c) for m in meshes for c in m.bound_box]
lo = mathutils.Vector((min(p[i] for p in pts) for i in range(3)))
hi = mathutils.Vector((max(p[i] for p in pts) for i in range(3)))
s = height / (hi.z - lo.z)
center = mathutils.Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))
rot = mathutils.Matrix.Rotation(math.radians(rot_z), 4, 'Z')
fix = rot @ mathutils.Matrix.Scale(s, 4) @ mathutils.Matrix.Translation(-center)
arm.matrix_world = fix @ arm.matrix_world

for m in meshes:
    m.name = base
    if m.active_material: m.active_material.name = base
arm.name = base + "_Rig"
os.makedirs(out_dir, exist_ok=True)
for img in bpy.data.images:
    kind = img.name.split("_")[0]
    img.filepath_raw = os.path.join(out_dir, f"{base}_{kind}.png"); img.file_format = 'PNG'; img.save()

# One NLA-free take per action.
actions = [a.name for a in bpy.data.actions]
if arm.animation_data is None: arm.animation_data_create()
arm.animation_data.action = bpy.data.actions[actions[0]] if actions else None
bpy.ops.export_scene.fbx(filepath=os.path.join(out_dir, base + ".fbx"), use_selection=False,
    object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
    axis_forward='-Z', axis_up='Y', bake_space_transform=False, path_mode='STRIP', embed_textures=False,
    mesh_smooth_type='FACE', add_leaf_bones=False, use_armature_deform_only=False,
    bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.5)
print("DONE scale", s, "actions", actions)
