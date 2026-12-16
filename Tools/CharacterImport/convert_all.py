#!/usr/bin/env python3
"""캐릭터 원본(Art/Characters/Source/models/*.glb)을 Unity 용 FBX + 텍스처로 한 번에 변환한다.

필요: Blender 4.x (명령줄 `blender`), numpy (Blender 의 glTF 가져오기가 사용)
사용법
  python3 Tools/CharacterImport/convert_all.py
  python3 Tools/CharacterImport/convert_all.py --only granny warrior

결과는 Assets/KimchiBreaker/Resources/KimchiBreaker/Characters/ 에 쓰이고,
변환한 FBX 를 다시 불러와 동작 9개/뼈/얼굴 방향을 확인한다.
새 캐릭터를 추가하면 Core/CharacterCatalog.cs 의 목록에도 추가해야 한다.
"""
import argparse
import json
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
SOURCE = os.path.join(PROJECT, "Art", "Characters", "Source", "models")
OUTPUT = os.path.join(PROJECT, "Assets", "KimchiBreaker", "Resources", "KimchiBreaker", "Characters")
ANIMS = {"Idle", "Walk", "Mix", "Slap_L", "Slap_R", "Cheer", "Surprised", "Sneeze", "HeadWhip"}


def run_blender(script, *args):
    result = subprocess.run(["blender", "-b", "--factory-startup", "-P", os.path.join(HERE, script), "--", *args],
                            capture_output=True, text=True)
    return result.returncode, result.stdout + result.stderr


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--only", nargs="*", help="변환할 캐릭터 id")
    args = parser.parse_args()

    ids = sorted(os.path.splitext(n)[0] for n in os.listdir(SOURCE) if n.endswith(".glb"))
    if args.only:
        ids = [i for i in ids if i in args.only]
    failed = 0
    for char_id in ids:
        code, log = run_blender("convert_character.py", os.path.join(SOURCE, char_id + ".glb"), OUTPUT, char_id)
        if code != 0 or "CONVERTED" not in log:
            print(f"[실패] {char_id}\n{log[-2000:]}")
            failed += 1
            continue
        code, log = run_blender("verify_fbx.py", os.path.join(OUTPUT, char_id + ".fbx"), char_id)
        line = next((l for l in log.splitlines() if l.startswith("VERIFY ")), None)
        info = json.loads(line[7:]) if line else {}
        problems = []
        if set(info.get("actions", [])) != ANIMS:
            problems.append("동작 목록 불일치: %s" % info.get("actions"))
        if info.get("bones") != 18:
            problems.append("뼈 개수 %s" % info.get("bones"))
        if not 1.2 <= info.get("height", 0) <= 2.0:
            problems.append("키 %s" % info.get("height"))
        status = "성공" if not problems else "확인 필요"
        failed += 1 if problems else 0
        print(f"[{status}] {char_id}: 키 {info.get('height')}m, 동작 {len(info.get('actions', []))}개, 재질 {info.get('materials')} {'; '.join(problems)}")
    print("완료" if not failed else f"문제 {failed}건")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
