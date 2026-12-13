"""Import a Tripo GLB, face it toward Blender -Y, scale to a target height, put the pivot at the feet,
export FBX (mesh only) and save its textures as PNG. Args: src.glb out_dir base_name height_m"""
import bpy, sys, math, mathutils, os
argv = sys.argv[sys.argv.index("--") + 1:]
src, out_dir, base, height = argv[0], argv[1], argv[2], float(argv[3])
rot_z = float(argv[4]) if len(argv) > 4 else 90.0  # Tripo output faces +X; Unity front is Blender +Y
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
bpy.ops.object.select_all(action='DESELECT')
for o in meshes: o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1: bpy.ops.object.join()
ob = bpy.context.view_layer.objects.active
ob.parent = None
ob.name = base; ob.data.name = base
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
ob.data.transform(mathutils.Matrix.Rotation(math.radians(rot_z), 4, 'Z'))
lo = mathutils.Vector((min(v.co[i] for v in ob.data.vertices) for i in range(3)))
hi = mathutils.Vector((max(v.co[i] for v in ob.data.vertices) for i in range(3)))
s = height / (hi.z - lo.z)
ob.data.transform(mathutils.Matrix.Translation((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z)))
ob.data.transform(mathutils.Matrix.Scale(s, 4))
ob.location = (0, 0, 0)
for o in list(bpy.context.scene.objects):
    if o != ob: bpy.data.objects.remove(o)
mat = ob.active_material; mat.name = base
os.makedirs(out_dir, exist_ok=True)
for img in bpy.data.images:
    kind = img.name.split("_")[0]
    img.filepath_raw = os.path.join(out_dir, f"{base}_{kind}.png"); img.file_format = 'PNG'; img.save()
bpy.ops.export_scene.fbx(filepath=os.path.join(out_dir, base + ".fbx"), use_selection=False,
    object_types={'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
    axis_forward='-Z', axis_up='Y', bake_space_transform=True, path_mode='STRIP', embed_textures=False,
    mesh_smooth_type='FACE', add_leaf_bones=False)
print("DONE dims", tuple(ob.dimensions), "tris", sum(len(p.vertices) - 2 for p in ob.data.polygons))
