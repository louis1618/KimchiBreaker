"""Blender 에서 실행: 변환된 FBX 를 다시 불러와 동작/키/얼굴 방향을 출력한다."""
import json
import sys

import bpy
import mathutils

fbx, char_id = sys.argv[sys.argv.index("--") + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
arm = [o for o in bpy.data.objects if o.type == "ARMATURE"][0]
mesh = [o for o in bpy.data.objects if o.type == "MESH"][0]
coords = [mesh.matrix_world @ v.co for v in mesh.data.vertices]
face_index = [i for i, m in enumerate(mesh.data.materials) if m and m.name.endswith("_Face")]
face_centers = [mesh.matrix_world @ p.center for p in mesh.data.polygons if face_index and p.material_index == face_index[0]]
face = sum(face_centers, mathutils.Vector()) / max(1, len(face_centers))
print("VERIFY", json.dumps({
    "id": char_id,
    "actions": sorted(a.name.split("|")[-1] for a in bpy.data.actions),
    "bones": len(arm.data.bones),
    "materials": [m.name for m in mesh.data.materials if m],
    "height": round(max(c.z for c in coords) - min(c.z for c in coords), 3),
    "face_dir_y": round(face.y, 3),
    "images": sorted(i.name for i in bpy.data.images),
}, ensure_ascii=False))
