"""Export the approved local wolf without saving or changing its Blender source.

Run Blender --background --python this_file.py -- <repository-root>.
The generated FBX and baked colour maps are licensed local-only assets.
"""
import json
import math
import os
import sys
import bpy

repo = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
source = os.path.join(repo, "ArtSource/Characters/Creatures/MutatedWolf_Redesign_v2.blend")
output = os.path.join(repo, "CargoSquad/Assets/_CargoSquad/Art/LocalMutatedWolfV2")
os.makedirs(output, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=source)
scene = bpy.data.scenes["CS_Wolf_R2"]
bpy.context.window.scene = scene
rig = bpy.data.objects["MW2_Rig"]
meshes = [obj for obj in scene.objects if obj.type == "MESH" and obj.parent == rig]
if len(rig.data.bones) != 35 or len(meshes) != 5:
    raise RuntimeError("Approved wolf rig or geometry is incomplete")
actions = {name: bpy.data.actions.get(name) for name in ("idle_loop", "walk_loop", "run_loop", "bite")}
if not all(actions.values()):
    raise RuntimeError("Approved animation actions are missing")
rig.animation_data_clear()
for bone in rig.pose.bones:
    bone.matrix_basis.identity()
scene.frame_set(0)
scene.render.engine = "CYCLES"
scene.cycles.samples = 4
scene.render.bake.use_pass_direct = False
scene.render.bake.use_pass_indirect = False
scene.render.bake.use_pass_color = True
scene.render.bake.margin = 8
scene.render.image_settings.file_format = "PNG"
manifest = {"source": os.path.relpath(source, repo), "bones": 35, "materials": []}
for obj in meshes:
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    if not obj.data.uv_layers:
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(island_margin=0.025)
        bpy.ops.object.mode_set(mode="OBJECT")
    size = 2048 if obj.name == "MW2_Body" else 1024
    image = bpy.data.images.new(obj.name + "_BaseColor", width=size, height=size)
    for material in obj.data.materials:
        if material is None:
            raise RuntimeError("Missing approved material on " + obj.name)
        material.use_nodes = True
        node = material.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = image
        material.node_tree.nodes.active = node
    bpy.ops.object.bake(type="DIFFUSE")
    image.filepath_raw = os.path.join(output, obj.name + "_BaseColor.png")
    image.file_format = "PNG"
    image.save()
    maps = {}
    for bake_type, suffix in (("NORMAL", "Normal"), ("ROUGHNESS", "Roughness"), ("EMIT", "Emission")):
        target = bpy.data.images.new(obj.name + "_" + suffix, width=size, height=size)
        target.colorspace_settings.name = "Non-Color" if suffix != "Emission" else "sRGB"
        for original in obj.data.materials:
            node = original.node_tree.nodes.new("ShaderNodeTexImage")
            node.image = target
            original.node_tree.nodes.active = node
        bpy.ops.object.bake(type=bake_type)
        target.filepath_raw = os.path.join(output, obj.name + "_" + suffix + ".png")
        target.file_format = "PNG"
        target.save()
        maps[suffix.lower()] = obj.name + "_" + suffix + ".png"
    # The procedural appearance is now represented by a colour map for URP.
    material = bpy.data.materials.new(obj.name + "_Baked")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    texture = nodes.new("ShaderNodeTexImage")
    texture.image = image
    material.node_tree.links.new(texture.outputs["Color"], nodes.get("Principled BSDF").inputs["Base Color"])
    material.diffuse_color = (1, 1, 1, 1)
    obj.data.materials.clear()
    obj.data.materials.append(material)
    for polygon in obj.data.polygons:
        polygon.material_index = 0
    manifest["materials"].append({"name": material.name, "texture": obj.name + "_BaseColor.png", **maps})

def export(path, animation):
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
        axis_forward="-Z", axis_up="Y", add_leaf_bones=False,
        use_armature_deform_only=False, bake_anim=animation,
        bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
        bake_anim_simplify_factor=0, bake_anim_step=1,
        path_mode="STRIP")

export(os.path.join(output, "MutatedWolfV2.fbx"), False)
rig.animation_data_create()
manifest["animations"] = []
for name, action in actions.items():
    rig.animation_data.action = action
    if hasattr(action, "slots") and len(action.slots):
        rig.animation_data.action_slot = action.slots[0]
    scene.frame_start = math.floor(action.frame_range[0])
    scene.frame_end = math.ceil(action.frame_range[1])
    export(os.path.join(output, name + ".fbx"), True)
    manifest["animations"].append({"name": name, "seconds": (scene.frame_end - scene.frame_start) / scene.render.fps})
with open(os.path.join(output, "export-manifest.json"), "w", encoding="utf-8") as handle:
    json.dump(manifest, handle, indent=2)
print("WOLF_V2_EXPORT_COMPLETE " + json.dumps(manifest))
