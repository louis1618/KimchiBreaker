#!/usr/bin/env python3
"""UI Toolkit 화면(GameUI.uxml + KimchiUI.uss)을 브라우저로 그려 스크린샷을 만든다.

Unity 에디터를 열지 않고 디자인을 확인하기 위한 근사 미리보기다. USS 를 CSS 로, UXML 을 HTML 로 바꾸고
화면별 예시 데이터를 채운 뒤 Playwright(Chromium)로 1920x1080 스크린샷을 찍는다.
실제 Unity 화면과 글자 렌더링/세부 간격이 약간 다를 수 있다.

사용법
  python3 Tools/UIPreview/preview.py --out <폴더> [--scene menu lobby hud ...]
"""
import argparse
import copy
import html
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
UI_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "KimchiBreaker", "Resources", "KimchiBreaker", "UI"))
NS = "{UnityEngine.UIElements}"

SEAT_COLORS = ["#F27390", "#59A6F2", "#73D973", "#FAC74D"]  # AvatarVisuals.SeatColor 와 같은 값

# ------------------------------------------------------------------ USS -> CSS

ALIGN_V = {"upper": "flex-start", "middle": "center", "lower": "flex-end"}
ALIGN_H = {"left": "flex-start", "center": "center", "right": "flex-end"}


def uss_to_css(uss):
    fonts = set()

    def font(match):
        name = os.path.splitext(os.path.basename(match.group(1)))[0]
        fonts.add((name, match.group(1)))
        return 'font-family: "%s"' % name

    css = re.sub(r'-unity-font-definition:\s*url\("([^"]+)"\)', font, uss)

    def align(match):
        v, h = match.group(1).split("-")
        return ("text-align: %s; justify-content: %s; align-items: %s" % (h, ALIGN_V[v], ALIGN_H[h]))

    css = re.sub(r"-unity-text-align:\s*([a-z]+-[a-z]+)", align, css)

    # 외곽선: 두 속성을 한 번에 다루기 위해 CSS 변수로 옮긴다
    css = re.sub(r"-unity-text-outline-width:\s*([0-9.]+)px", r"--ow: \1px", css)
    css = re.sub(r"-unity-text-outline-color:\s*([^;]+)", r"--oc: \1", css)
    css = css.replace("-unity-font-style: bold", "font-weight: bold")
    css = css.replace("cursor: link", "cursor: pointer")
    face = "".join('@font-face { font-family: "%s"; src: url("%s"); }\n' % (n, os.path.join(UI_DIR, p)) for n, p in sorted(fonts))
    base = """
* { box-sizing: border-box; }
body { margin: 0; width: 1920px; height: 1080px; overflow: hidden; }
.scene { position: absolute; inset: 0; background:
  linear-gradient(#cfd9e3 0%, #dfe6ec 38%, #8f8f86 38.2%, #a9a99f 100%); }
.scene::after { content: ""; position: absolute; left: 640px; top: 470px; width: 640px; height: 380px;
  background: #ff8db4; border: 18px solid #e86b9a; transform: perspective(900px) rotateX(55deg); }
.ve, .lbl, .btn, .field, .scroll { display: flex; flex-direction: column; position: relative; flex-shrink: 1;
  min-width: 0; min-height: 0; border-style: solid; border-width: 0; }
.lbl { white-space: nowrap; }
.btn { align-items: center; justify-content: center; text-align: center; white-space: nowrap; }
.lbl, .btn { -webkit-text-stroke: calc(var(--ow, 0px) * 2) var(--oc, transparent); paint-order: stroke fill; }
.field > input { all: unset; display: flex; box-sizing: border-box; border-style: solid; }
.scroll { overflow: hidden; }
.kb-root { font-size: 24px; }
"""
    return face + base + css


# ------------------------------------------------------------------ UXML -> HTML

def to_html(element):
    tag = element.tag.replace(NS, "")
    if tag == "Style":
        return ""
    attrs = element.attrib
    classes = attrs.get("class", "")
    name = attrs.get("name")
    style = attrs.get("style", "")
    extra = ' style="%s"' % html.escape(style) if style else ""
    ident = ' id="%s"' % name if name else ""
    pointer = ' data-ignore="1"' if attrs.get("picking-mode") == "Ignore" else ""
    children = "".join(to_html(child) for child in element)
    text = html.escape(attrs.get("text", "")).replace("\n", "<br>")
    if tag == "UXML":
        # Unity 에서는 UIDocument 의 루트가 화면 전체를 채운다
        return '<div class="ve" style="position:absolute;left:0;top:0;width:1920px;height:1080px">%s</div>' % children
    if tag == "VisualElement":
        return '<div class="ve %s"%s%s%s>%s</div>' % (classes, ident, extra, pointer, children)
    if tag == "Label":
        return '<div class="lbl %s"%s%s>%s%s</div>' % (classes, ident, extra, text, children)
    if tag == "Button":
        return '<div class="btn %s"%s%s>%s%s</div>' % (classes, ident, extra, text, children)
    if tag == "TextField":
        value = html.escape(attrs.get("value", ""))
        return ('<div class="field %s"%s%s><input class="unity-base-text-field__input unity-text-field__input" value="%s"></div>'
                % (classes, ident, extra, value))
    if tag == "ScrollView":
        return '<div class="scroll %s"%s%s>%s</div>' % (classes, ident, extra, children)
    return '<div class="ve %s"%s>%s</div>' % (classes, ident, children)


# ------------------------------------------------------------------ 예시 데이터

class Doc:
    def __init__(self, root):
        self.root = root
        self.by_name = {e.attrib["name"]: e for e in root.iter() if "name" in e.attrib}

    def get(self, name):
        return self.by_name[name]

    def text(self, name, value):
        self.get(name).set("text", value)

    def add_class(self, name, cls):
        e = self.get(name)
        e.set("class", (e.attrib.get("class", "") + " " + cls).strip())

    def remove_class(self, name, cls):
        e = self.get(name)
        e.set("class", " ".join(c for c in e.attrib.get("class", "").split() if c != cls))

    def hide(self, name):
        self.add_class(name, "kb-hidden")

    def style(self, name, value):
        e = self.get(name)
        e.set("style", (e.attrib.get("style", "") + ";" + value).strip(";"))

    def child(self, parent, tag, cls, text=None, style=None):
        e = ET.SubElement(self.get(parent) if isinstance(parent, str) else parent, NS + tag, {"class": cls})
        if text is not None:
            e.set("text", text)
        if style:
            e.set("style", style)
        return e


SCREENS = ["screen-loading", "screen-menu", "screen-busy", "screen-lobby", "screen-charselect", "screen-hud", "screen-finale", "screen-pause", "screen-fatal"]

# 캐릭터 선택 무대 대신 쓸 그림(--showcase). Unity 에서는 CharacterShowcase 의 렌더 텍스처가 들어간다.
SHOWCASE_IMAGE = None


def only(doc, *visible):
    for screen in SCREENS:
        if screen not in visible:
            doc.hide(screen)


def pips(doc, parent, wins, target):
    for i in range(min(target, 10)):
        doc.child(parent, "VisualElement", "kb-pip" + (" kb-pip--on" if i < wins else ""))


PLAYERS = [("김장고수", "김장 할머니", 7, 2, 2), ("배추도사", "부녀회장 아줌마", 4, 1, 3), ("막타장인", "휴가 나온 군인 아들", 9, 3, 1), ("", "", 0, 0, 0)]


def scene_loading(doc):
    only(doc, "screen-loading")
    doc.style("loading-fill", "width: 62%")
    doc.text("loading-message", "네트워크 모듈 준비 중...")


def scene_menu(doc):
    only(doc, "screen-menu")
    doc.get("nickname").set("value", "김장고수")
    doc.get("join-code").set("value", "K7Q2PX")
    doc.hide("online-notice")
    doc.hide("room-empty")
    for name, count in [("김장고수의 방", 2), ("배추도사의 방", 3), ("막타장인의 방", 1)]:
        room = doc.child("room-list", "VisualElement", "kb-room")
        doc.child(room, "Label", "kb-room-name", name)
        doc.child(room, "Label", "kb-room-count", "%d/4" % count)
        doc.child(room, "Button", "kb-button kb-button--small kb-button--green", "참가")


def scene_menu_unlinked(doc):
    scene_menu(doc)
    doc.remove_class("online-notice", "kb-hidden")
    doc.text("online-notice", "온라인 방을 쓰려면 이 프로젝트를 Unity Cloud 에 연결해야 합니다. (Edit → Project Settings → Services)")
    for name in ("btn-create", "btn-join"):
        doc.style(name, "opacity:0.55")
    doc.get("room-list").clear()
    doc.remove_class("room-empty", "kb-hidden")


def scene_busy(doc):
    only(doc, "screen-menu", "screen-busy")
    doc.hide("room-empty")


def scene_lobby(doc):
    only(doc, "screen-lobby")
    doc.text("room-code", "K7Q2PX")
    for i, (name, char, _, _, _) in enumerate(PLAYERS):
        doc.style("seat%d-band" % i, "background-color:%s" % SEAT_COLORS[i])
        if not name:
            doc.add_class("seat%d" % i, "kb-seat--empty")
            doc.hide("seat%d-band" % i)
            doc.hide("seat%d-body" % i)
            continue
        doc.hide("seat%d-empty" % i)
        doc.text("seat%d-name" % i, name)
        doc.text("seat%d-char" % i, char)
        if i != 0:
            doc.hide("seat%d-host" % i)
        if i != 1:
            doc.hide("seat%d-me" % i)
        else:
            doc.add_class("seat1", "kb-seat--me")
        ready = i in (0, 2)
        doc.text("seat%d-ready" % i, "준비 완료" if ready else "대기 중")
        if ready:
            doc.add_class("seat%d-ready" % i, "kb-ready--on")
    doc.style("char-swatch", "background-color:#4EA8DE")
    doc.text("char-name", "부녀회장 아줌마")
    doc.text("char-desc", "거대 썬캡 + 형광 등산복. 챙이 시선 방향을 알려 준다.")
    doc.get("btn-start").set("text", "준비 완료!")
    doc.text("start-hint", "방장이 시작하면 바로 김장이 시작됩니다")


def hud_common(doc):
    only(doc, "screen-hud")
    for i, (name, char, kimchi, wins, _) in enumerate(PLAYERS):
        if not name:
            doc.hide("chip%d" % i)
            continue
        doc.style("chip%d-band" % i, "background-color:%s" % SEAT_COLORS[i])
        doc.text("chip%d-name" % i, name)
        doc.text("chip%d-kimchi" % i, str(kimchi))
        pips(doc, "chip%d-pips" % i, wins, 5)
    doc.add_class("chip1", "kb-chip--me")
    for name in ("countdown", "result-panel", "lottery-panel"):
        doc.hide(name)


def add_nametags(doc):
    for x, y, name, seat in [(560, 520, "김장고수", 0), (1380, 500, "막타장인", 2)]:
        doc.child("nametags", "Label", "kb-nametag", name, "left:%dpx;top:%dpx;border-color:%s" % (x, y, SEAT_COLORS[seat]))


def scene_hud(doc):
    hud_common(doc)
    doc.text("timer-text", "1:07")
    add_nametags(doc)
    doc.add_class("kimchi-pop", "kb-kimchi-pop--show")


def scene_hud_danger(doc):
    hud_common(doc)
    doc.text("timer-text", "0:08")
    doc.add_class("timer", "kb-timer--danger")
    doc.hide("skill-passive")
    doc.add_class("crosshair", "kb-crosshair--hit")


def scene_intro(doc):
    hud_common(doc)
    doc.remove_class("countdown", "kb-hidden")
    doc.text("timer-text", "1:30")
    doc.hide("skill-passive")
    doc.hide("skill-active")
    doc.hide("crosshair")
    doc.hide("kimchi-pop")


def scene_result(doc):
    hud_common(doc)
    doc.remove_class("result-panel", "kb-hidden")
    for name in ("skill-passive", "skill-active", "crosshair", "kimchi-pop"):
        doc.hide(name)
    ordered = sorted([p for p in PLAYERS if p[0]], key=lambda p: -p[2])
    doc.text("result-sub", "이번 라운드 승리: %s" % ordered[0][0])
    for i in range(4):
        if i >= len(ordered):
            doc.hide("row%d" % i)
            continue
        name, char, kimchi, wins, tickets = ordered[i]
        seat = [p[0] for p in PLAYERS].index(name)
        doc.text("row%d-name" % i, name)
        doc.text("row%d-char" % i, char)
        doc.text("row%d-kimchi" % i, str(kimchi))
        doc.text("row%d-tickets" % i, str(kimchi))
        doc.style("row%d-band" % i, "background-color:%s" % SEAT_COLORS[seat])
        pips(doc, "row%d-wins" % i, wins, 5)
    doc.add_class("row0", "kb-result-row--winner")
    doc.add_class("row0-rank", "kb-rank--1")
    doc.text("result-footer", "다음 라운드 스킬: 배추도사 - 양념 폭탄")


def stage_common(doc):
    hud_common(doc)
    doc.remove_class("lottery-panel", "kb-hidden")
    for name in ("skill-passive", "skill-active", "crosshair", "kimchi-pop"):
        doc.hide(name)


def scene_settlement(doc):
    stage_common(doc)
    doc.text("stage-title", "정산! 김치 1개 = 번호표 1장")
    doc.text("lottery-jar", "번호표 20장이 장독대로 쏙쏙!")
    doc.text("stage-caption", "라운드 승리: 막타장인!")
    doc.add_class("lottery-reveal", "kb-stage-reveal--hidden")


def scene_lottery_suspense(doc):
    stage_common(doc)
    doc.text("lottery-jar", "장독대 속 번호표 20장")
    doc.text("stage-caption", "두근두근...")
    doc.add_class("lottery-reveal", "kb-stage-reveal--hidden")


def scene_lottery(doc):
    stage_common(doc)
    doc.hide("stage-caption")
    doc.text("lottery-jar", "장독대 속 번호표 20장")
    doc.text("ticket-number", "13")
    doc.text("lottery-winner", "배추도사 님 당첨!")


def scene_finale(doc):
    only(doc, "screen-finale")
    doc.text("finale-name", "막타장인")
    doc.text("finale-char", "휴가 나온 군인 아들")
    doc.hide("finale-wait")
    import random
    rnd = random.Random(3)
    colors = ["#E8352B", "#8FD14F", "#FFC93C", "#FF5C93", "#FFFFFF"]
    for _ in range(70):
        doc.child("confetti", "VisualElement", "kb-confetto",
                  style="left:%dpx;top:%dpx;rotate:%ddeg;background-color:%s" % (rnd.randint(0, 1900), rnd.randint(-20, 1000), rnd.randint(0, 360), rnd.choice(colors)))


def charselect_common(doc):
    scene_lobby(doc)
    doc.remove_class("screen-charselect", "kb-hidden")
    if SHOWCASE_IMAGE:
        doc.style("cs-view", "background-image:url('file://%s');background-size:cover;background-position:center" % SHOWCASE_IMAGE)
    doc.text("cs-index", "2 / 6")
    doc.text("cs-name", "부녀회장 아줌마")
    doc.text("cs-desc", "거대 썬캡 + 형광 등산복. 챙이 시선 방향을 알려 준다.")
    doc.style("cs-accent", "background-color:#4EA8DE")
    doc.add_class("cs-dot1", "kb-cs-dot--active")
    doc.add_class("cs-dot1", "kb-cs-dot--mine")
    doc.add_class("cs-dot0", "kb-cs-dot--taken")
    doc.add_class("cs-dot3", "kb-cs-dot--taken")


def scene_charselect(doc):
    charselect_common(doc)
    doc.hide("cs-taken")
    doc.get("btn-cs-select").set("text", "이대로 할게요!")


def scene_charselect_taken(doc):
    charselect_common(doc)
    doc.hide("cs-mine")
    doc.text("cs-taken-text", "김장고수 님이 골랐어요")
    doc.get("btn-cs-select").set("text", "선택할 수 없어요")
    doc.style("btn-cs-select", "opacity:0.75;background-color:#9AA3AB;color:#EEF1F3")


def scene_pause(doc):
    hud_common(doc)
    doc.text("timer-text", "0:41")
    doc.remove_class("screen-pause", "kb-hidden")


def scene_toast(doc):
    scene_menu(doc)
    doc.text("toast-text", "방을 찾을 수 없습니다. 방 코드를 다시 확인하세요.")
    doc.add_class("toast", "kb-toast--show")


SCENES = {
    "loading": scene_loading,
    "menu": scene_menu,
    "menu_unlinked": scene_menu_unlinked,
    "busy": scene_busy,
    "toast": scene_toast,
    "lobby": scene_lobby,
    "charselect": scene_charselect,
    "charselect_taken": scene_charselect_taken,
    "intro": scene_intro,
    "hud": scene_hud,
    "hud_danger": scene_hud_danger,
    "result": scene_result,
    "settlement": scene_settlement,
    "lottery_suspense": scene_lottery_suspense,
    "lottery": scene_lottery,
    "finale": scene_finale,
    "pause": scene_pause,
}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", required=True)
    parser.add_argument("--scene", nargs="*")
    parser.add_argument("--showcase", help="캐릭터 선택 무대 자리에 넣을 그림(PNG)")
    args = parser.parse_args()
    global SHOWCASE_IMAGE
    SHOWCASE_IMAGE = os.path.abspath(args.showcase) if args.showcase else None
    os.makedirs(args.out, exist_ok=True)

    with open(os.path.join(UI_DIR, "KimchiUI.uss"), encoding="utf-8") as f:
        css = uss_to_css(f.read())
    template = ET.parse(os.path.join(UI_DIR, "GameUI.uxml")).getroot()

    pages = []
    for name in args.scene or SCENES:
        root = copy.deepcopy(template)
        doc = Doc(root)
        SCENES[name](doc)
        body = to_html(root)
        page = os.path.join(args.out, name + ".html")
        with open(page, "w", encoding="utf-8") as f:
            f.write('<!doctype html><meta charset="utf-8"><style>%s</style><body><div class="scene"></div>%s</body>' % (css, body))
        pages.append((page, os.path.join(args.out, name + ".png")))

    script = """
const { chromium } = require('playwright');
(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
  for (const [html, png] of %s) {
    await page.goto('file://' + html);
    await page.evaluate(() => document.fonts.ready);
    await page.screenshot({ path: png });
  }
  await browser.close();
})();
""" % json.dumps(pages)
    runner = os.path.join(args.out, "shot.js")
    with open(runner, "w", encoding="utf-8") as f:
        f.write(script)
    subprocess.run(["node", runner], check=True)
    for _, png in pages:
        print(png)
    return 0


if __name__ == "__main__":
    sys.exit(main())
