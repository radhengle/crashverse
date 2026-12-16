# AI image-to-3D models for L1 (Tide Watchtower): TRELLIS (MIT, microsoft/TRELLIS via the trellis-community HF Space) meshes
# generated from crops of design/level_concepts_v1/L01_v2_goal.png. Cleans each GLB up: join, decimate to a tri budget,
# centre on x/z with the base at y 0, height 1 (runtime fits it to the layout), and exports
#   Resources/Kingdom/Meshes/Tide_AI_<Name>.bytes (CVM1, one object AI_<Name>) and Resources/Kingdom/Textures/T_AI_<Name>.png.
# Usage: blender -b --python prep_ai.py -- <src.glb> <Name> <max_tris> <repo_root>
import bpy, sys, os, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'kingdom'))
import cvm_export
a = sys.argv[sys.argv.index('--') + 1:]; src, name, budget, root = a[0], a[1], int(a[2]), a[3]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
bpy.ops.object.select_all(action='DESELECT')
for o in objs: o.select_set(True)
bpy.context.view_layer.objects.active = objs[0]
if len(objs) > 1: bpy.ops.object.join()
o = bpy.context.view_layer.objects.active
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
o.data.name = o.name = 'AI_' + name
# merge the split seams first so the collapse keeps a closed surface, then decimate to the budget
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.remove_doubles(threshold=1e-5); bpy.ops.object.mode_set(mode='OBJECT')
tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
if tris > budget:
    m = o.modifiers.new('dec', 'DECIMATE'); m.ratio = budget / tris; m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=m.name)
tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
# normalise: base at z 0, centred in x/y, height 1
import mathutils
bb = [o.matrix_world @ mathutils.Vector(c) for c in o.bound_box]
mn = mathutils.Vector([min(v[i] for v in bb) for i in range(3)]); mx = mathutils.Vector([max(v[i] for v in bb) for i in range(3)])
h = mx.z - mn.z; s = 1.0 / h
for v in o.data.vertices:
    v.co = mathutils.Vector(((v.co.x - (mn.x + mx.x) / 2) * s, (v.co.y - (mn.y + mx.y) / 2) * s, (v.co.z - mn.z) * s))
o.data.update()
# smooth shading keeps the baked texture free of facet noise
for p in o.data.polygons: p.use_smooth = True
# drop vertex colours (the GlossyPBR shader reads R as a damage mask)
while o.data.color_attributes: o.data.color_attributes.remove(o.data.color_attributes[0])
mesh_out = os.path.join(root, 'Assets/_Project/Resources/Kingdom/Meshes/Tide_AI_%s.bytes' % name)
cvm_export.export(mesh_out, [o])
img = None
for mat in o.data.materials:
    if mat and mat.use_nodes:
        for n in mat.node_tree.nodes:
            if n.type == 'TEX_IMAGE' and n.image: img = n.image; break
    if img: break
tex_out = os.path.join(root, 'Assets/_Project/Resources/Kingdom/Textures/T_AI_%s.png' % name)
if img:
    img.filepath_raw = tex_out; img.file_format = 'PNG'; img.save()
print('AI_PREP', name, 'tris', tris, 'dims', [round(x, 3) for x in (mx - mn) * s], 'tex', bool(img))
if os.environ.get('AI_PREVIEW'):
    bpy.ops.export_scene.gltf(filepath=os.path.join(os.environ['AI_PREVIEW'], name + '.glb'), use_selection=False)
