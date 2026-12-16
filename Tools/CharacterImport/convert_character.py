"""Blender 에서 실행: 캐릭터 GLB 를 Unity 용 FBX + 텍스처 PNG 로 변환한다.

사용법 (convert_all.py 가 호출한다)
  blender -b --factory-startup -P convert_character.py -- <입력.glb> <출력폴더> <캐릭터id>

결과
  <출력폴더>/<id>.fbx         뼈대 + 메시 + 애니메이션(동작마다 하나의 take, 이름은 "<id>|<동작>")
  <출력폴더>/<id>_body.png    몸/포인트 텍스처
  <출력폴더>/<id>_face.png    표정 아틀라스(4x2)
"""
import os
import sys

import bpy

ANIMS = ["Idle", "Walk", "Mix", "Slap_L", "Slap_R", "Cheer", "Surprised", "Sneeze", "HeadWhip"]

glb, out_dir, char_id = sys.argv[sys.argv.index("--") + 1:][:3]
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)

armatures = [o for o in bpy.data.objects if o.type == "ARMATURE"]
if len(armatures) != 1:
    raise SystemExit("armature count %d" % len(armatures))
armature = armatures[0]
armature.name = char_id
meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == armature]
if len(meshes) != 1:
    raise SystemExit("character mesh count %d" % len(meshes))
mesh = meshes[0]
mesh.name = char_id + "_Mesh"

# glTF 가져오기가 만든 보조 오브젝트(뼈 표시용 구 등)는 내보내지 않는다.
for obj in list(bpy.data.objects):
    if obj not in (armature, mesh):
        bpy.data.objects.remove(obj, do_unlink=True)

# 동작 이름 정리: "Idle_granny" -> "Idle"
for action in bpy.data.actions:
    base = action.name
    if base.endswith("_" + char_id):
        base = base[: -(len(char_id) + 1)]
    action.name = base
    action.use_fake_user = True
missing = [a for a in ANIMS if a not in bpy.data.actions]
if missing:
    raise SystemExit("missing actions: %s" % missing)

anim = armature.animation_data
if anim:
    for track in list(anim.nla_tracks):
        anim.nla_tracks.remove(track)
    anim.action = bpy.data.actions["Idle"]

# 텍스처를 파일로 저장하고 FBX 가 파일 이름으로 참조하게 한다.
for image in bpy.data.images:
    if image.size[0] == 0:
        continue
    kind = "face" if image.name.endswith("_face") or image.size[1] * 2 == image.size[0] else "body"
    path = os.path.join(out_dir, "%s_%s.png" % (char_id, kind))
    image.filepath_raw = path
    image.file_format = "PNG"
    image.save()
    image.filepath = path

bpy.ops.export_scene.fbx(
    filepath=os.path.join(out_dir, char_id + ".fbx"),
    use_selection=False,
    object_types={"ARMATURE", "MESH"},
    apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z",
    axis_up="Y",
    bake_space_transform=False,
    use_mesh_modifiers=True,
    mesh_smooth_type="FACE",
    add_leaf_bones=False,
    primary_bone_axis="Y",
    secondary_bone_axis="X",
    use_armature_deform_only=False,
    bake_anim=True,
    bake_anim_use_all_bones=True,
    bake_anim_use_all_actions=True,
    bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True,
    bake_anim_simplify_factor=0.0,
    path_mode="STRIP",
    embed_textures=False,
)
print("CONVERTED", char_id)
