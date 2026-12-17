#!/usr/bin/env python3
"""GameUI.uxml 생성기. 같은 모양이 4번 반복되는 부분(좌석/점수칩/결과 줄)을 오타 없이 만들기 위해 쓴다.
UXML 을 직접 고쳐도 되지만, 구조를 크게 바꿀 때는 이 스크립트를 고친 뒤 다시 생성한다.
  python3 Tools/UIPreview/build_uxml.py
"""
import os

OUT = os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "KimchiBreaker", "Resources", "KimchiBreaker", "UI", "GameUI.uxml")


def seat(i):
    return f'''
                    <ui:VisualElement name="seat{i}" class="kb-seat">
                        <ui:VisualElement name="seat{i}-band" class="kb-seat-band">
                            <ui:Label name="seat{i}-number" text="{i + 1}" class="kb-seat-number" />
                            <ui:Label name="seat{i}-host" text="방장" class="kb-tag" />
                            <ui:Label name="seat{i}-me" text="나" class="kb-tag kb-tag--me" />
                        </ui:VisualElement>
                        <ui:VisualElement name="seat{i}-body" class="kb-seat-body">
                            <ui:VisualElement>
                                <ui:Label name="seat{i}-name" text="플레이어" class="kb-seat-name" />
                                <ui:Label name="seat{i}-char" text="캐릭터" class="kb-seat-char" />
                            </ui:VisualElement>
                            <ui:Label name="seat{i}-ready" text="대기 중" class="kb-ready" />
                        </ui:VisualElement>
                        <ui:Label name="seat{i}-empty" text="빈 자리" class="kb-seat-empty-text" />
                    </ui:VisualElement>'''


def chip(i):
    return f'''
                <ui:VisualElement name="chip{i}" class="kb-chip">
                    <ui:VisualElement name="chip{i}-band" class="kb-chip-band" />
                    <ui:VisualElement class="kb-chip-body">
                        <ui:Label name="chip{i}-name" text="플레이어" class="kb-chip-name" />
                        <ui:VisualElement name="chip{i}-pips" class="kb-pips" />
                    </ui:VisualElement>
                    <ui:VisualElement class="kb-chip-score">
                        <ui:Label name="chip{i}-kimchi" text="0" class="kb-chip-kimchi" />
                        <ui:Label text="김치" class="kb-chip-caption" />
                    </ui:VisualElement>
                </ui:VisualElement>'''


def result_row(i):
    return f'''
                    <ui:VisualElement name="row{i}" class="kb-result-row">
                        <ui:Label name="row{i}-rank" text="{i + 1}" class="kb-rank" />
                        <ui:VisualElement name="row{i}-band" class="kb-result-band" />
                        <ui:Label name="row{i}-name" text="플레이어" class="kb-result-name" />
                        <ui:Label name="row{i}-char" text="캐릭터" class="kb-result-char" />
                        <ui:VisualElement class="kb-grow" />
                        <ui:VisualElement class="kb-result-stat">
                            <ui:Label name="row{i}-kimchi" text="0" class="kb-result-stat-value" />
                            <ui:Label text="김치" class="kb-result-stat-caption" />
                        </ui:VisualElement>
                        <ui:VisualElement class="kb-result-stat">
                            <ui:Label name="row{i}-tickets" text="0" class="kb-result-stat-value" />
                            <ui:Label text="번호표" class="kb-result-stat-caption" />
                        </ui:VisualElement>
                        <ui:VisualElement class="kb-result-stat kb-result-stat--wins">
                            <ui:VisualElement name="row{i}-wins" class="kb-pips" />
                            <ui:Label text="승수" class="kb-result-stat-caption" />
                        </ui:VisualElement>
                    </ui:VisualElement>'''


LOGO = '''<ui:VisualElement class="kb-logo">
                    <ui:Label text="김치 터트리기" class="kb-logo-kr" />
                    <ui:Label text="KIMCHI BREAKER" class="kb-logo-en" />
                </ui:VisualElement>'''

UXML = f'''<ui:UXML xmlns:ui="UnityEngine.UIElements" xmlns:uie="UnityEditor.UIElements" editor-extension-mode="False">
    <!-- 이 파일은 Tools/UIPreview/build_uxml.py 로 생성했다. 스타일은 KimchiUI.uss -->
    <Style src="KimchiUI.uss" />
    <ui:VisualElement name="root" class="kb-root" picking-mode="Ignore">

        <!-- ============================== 메인 메뉴 ============================== -->
        <ui:VisualElement name="screen-menu" class="kb-screen kb-menu">
            <ui:VisualElement class="kb-menu-left">
                {LOGO}
                <ui:VisualElement class="kb-card-shadow kb-menu-card">
                    <ui:VisualElement class="kb-card">
                        <ui:Label text="닉네임" class="kb-section-label" />
                        <ui:TextField name="nickname" max-length="12" class="kb-field" />
                        <ui:Label text="방 만들기" class="kb-section-label" />
                        <ui:VisualElement class="kb-visibility">
                            <ui:Button name="vis-public" text="공개 방" class="kb-seg kb-seg--on" />
                            <ui:Button name="vis-private" text="비공개 방" class="kb-seg" />
                        </ui:VisualElement>
                        <ui:Button name="btn-create" text="방 만들기" class="kb-button kb-button--big" />
                        <ui:VisualElement class="kb-join-row">
                            <ui:TextField name="join-code" max-length="12" class="kb-field kb-field--code" />
                            <ui:Button name="btn-join" text="코드로 참가" class="kb-button kb-button--green" />
                        </ui:VisualElement>
                        <ui:Label name="online-notice" text="" class="kb-notice" />
                        <ui:VisualElement name="dev-section" class="kb-dev">
                            <ui:Label text="개발용 직접 연결 (배포 빌드에서는 숨겨짐)" class="kb-dev-title" />
                            <ui:VisualElement class="kb-row">
                                <ui:Button name="btn-lan" text="같은 네트워크 허용: 끔" class="kb-button kb-button--small kb-button--steel" />
                                <ui:Button name="btn-host-direct" text="직접 연결 방 열기" class="kb-button kb-button--small" />
                            </ui:VisualElement>
                            <ui:VisualElement class="kb-row">
                                <ui:TextField name="ip-address" max-length="40" class="kb-field" />
                                <ui:Button name="btn-join-ip" text="IP로 참가" class="kb-button kb-button--small kb-button--green" />
                            </ui:VisualElement>
                        </ui:VisualElement>
                    </ui:VisualElement>
                </ui:VisualElement>
            </ui:VisualElement>
            <ui:VisualElement class="kb-menu-right">
                <ui:VisualElement class="kb-card-shadow">
                    <ui:VisualElement class="kb-card kb-rooms-card">
                        <ui:VisualElement class="kb-rooms-header">
                            <ui:Label text="공개 방" class="kb-rooms-title" />
                            <ui:Button name="btn-refresh" class="kb-button kb-button--steel kb-button--icon">
                                <ui:VisualElement class="kb-refresh" />
                            </ui:Button>
                        </ui:VisualElement>
                        <ui:ScrollView name="room-list" class="kb-room-list" />
                        <ui:VisualElement name="room-empty" class="kb-empty">
                            <ui:VisualElement class="kb-empty-icon" />
                            <ui:Label name="room-empty-text" text="아직 열린 김장판이 없어요.&#10;직접 방을 만들어 보세요!" class="kb-empty-text" />
                        </ui:VisualElement>
                    </ui:VisualElement>
                </ui:VisualElement>
            </ui:VisualElement>
        </ui:VisualElement>

        <!-- ============================== 대기실 ============================== -->
        <ui:VisualElement name="screen-lobby" class="kb-screen kb-lobby" picking-mode="Ignore">
            <ui:VisualElement class="kb-lobby-top" picking-mode="Ignore">
                <ui:Label text="김장 대기실" class="kb-lobby-title" />
                <ui:VisualElement class="kb-row">
                    <ui:VisualElement name="code-chip" class="kb-code-chip">
                        <ui:Label text="방 코드" class="kb-code-caption" />
                        <ui:Label name="room-code" text="------" class="kb-code" />
                        <ui:Button name="btn-copy" text="복사" class="kb-button kb-button--small" />
                    </ui:VisualElement>
                    <ui:Label name="room-badge" text="공개 방" class="kb-badge" />
                </ui:VisualElement>
            </ui:VisualElement>
            <ui:VisualElement class="kb-lobby-bottom" picking-mode="Ignore">
                <ui:VisualElement class="kb-seats" picking-mode="Ignore">{seat(0)}{seat(1)}{seat(2)}{seat(3)}
                </ui:VisualElement>
                <ui:VisualElement class="kb-lobby-side">
                    <ui:VisualElement class="kb-card-shadow">
                        <ui:VisualElement class="kb-card">
                            <ui:Label text="내 캐릭터" class="kb-section-label" />
                            <ui:VisualElement class="kb-char-row">
                                <ui:VisualElement name="char-swatch" class="kb-char-swatch" />
                                <ui:VisualElement class="kb-char-info">
                                    <ui:Label name="char-name" text="김장 할머니" class="kb-char-name" />
                                    <ui:Label name="char-desc" text="뽀글 파마 + 꽃조끼 + 몸빼. 김장 숙련자." class="kb-char-desc" />
                                </ui:VisualElement>
                            </ui:VisualElement>
                            <ui:Button name="btn-char-open" text="캐릭터 고르기" class="kb-button kb-button--small kb-char-open" />
                        </ui:VisualElement>
                    </ui:VisualElement>
                    <ui:VisualElement class="kb-card-shadow">
                        <ui:VisualElement class="kb-card">
                            <ui:Label text="게임 설정" class="kb-section-label" />
                            <ui:VisualElement class="kb-stepper">
                                <ui:Label text="목표 승수" class="kb-stepper-label" />
                                <ui:Button name="btn-wins-minus" class="kb-button kb-button--icon kb-button--red"><ui:VisualElement class="kb-minus" /></ui:Button>
                                <ui:Label name="wins-value" text="5승" class="kb-stepper-value" />
                                <ui:Button name="btn-wins-plus" class="kb-button kb-button--icon kb-button--green"><ui:VisualElement class="kb-plus"><ui:VisualElement class="kb-plus-v" /></ui:VisualElement></ui:Button>
                            </ui:VisualElement>
                            <ui:VisualElement class="kb-stepper">
                                <ui:Label text="라운드 시간" class="kb-stepper-label" />
                                <ui:Button name="btn-time-minus" class="kb-button kb-button--icon kb-button--red"><ui:VisualElement class="kb-minus" /></ui:Button>
                                <ui:Label name="time-value" text="90초" class="kb-stepper-value" />
                                <ui:Button name="btn-time-plus" class="kb-button kb-button--icon kb-button--green"><ui:VisualElement class="kb-plus"><ui:VisualElement class="kb-plus-v" /></ui:VisualElement></ui:Button>
                            </ui:VisualElement>
                        </ui:VisualElement>
                    </ui:VisualElement>
                    <ui:VisualElement>
                        <ui:Button name="btn-start" text="김장 시작!" class="kb-button kb-button--big kb-button--green" />
                        <ui:Label name="start-hint" text="" class="kb-hint" />
                    </ui:VisualElement>
                    <ui:Button name="btn-leave" text="방 나가기" class="kb-button kb-button--small kb-button--steel" />
                </ui:VisualElement>
            </ui:VisualElement>
        </ui:VisualElement>

        <!-- ============================== 인게임 ============================== -->
        <ui:VisualElement name="screen-hud" class="kb-screen" picking-mode="Ignore">
            <ui:VisualElement name="nametags" class="kb-nametags" picking-mode="Ignore" />
            <ui:VisualElement class="kb-hud-top" picking-mode="Ignore">
                <ui:VisualElement class="kb-chips" picking-mode="Ignore">{chip(0)}{chip(1)}
                </ui:VisualElement>
                <ui:VisualElement class="kb-timer-wrap" picking-mode="Ignore">
                    <ui:VisualElement name="timer" class="kb-timer">
                        <ui:Label name="timer-text" text="1:30" class="kb-timer-text" />
                    </ui:VisualElement>
                    <ui:Label name="round-label" text="1 라운드 | 5승 선승" class="kb-round-label" />
                </ui:VisualElement>
                <ui:VisualElement class="kb-chips kb-chips--right" picking-mode="Ignore">{chip(2)}{chip(3)}
                </ui:VisualElement>
            </ui:VisualElement>
            <ui:VisualElement name="crosshair" class="kb-crosshair" picking-mode="Ignore">
                <ui:VisualElement class="kb-crosshair-dot" />
            </ui:VisualElement>
            <ui:Label name="kimchi-pop" text="+1 김치!" class="kb-kimchi-pop" picking-mode="Ignore" />
            <ui:VisualElement name="skill-passive" class="kb-card kb-skill kb-skill--passive" picking-mode="Ignore">
                <ui:VisualElement class="kb-skill-icon"><ui:Label text="P" class="kb-skill-icon-text" /></ui:VisualElement>
                <ui:VisualElement class="kb-skill-text">
                    <ui:Label text="패시브 스킬" class="kb-skill-type" />
                    <ui:Label name="passive-name" text="불꽃 고무장갑" class="kb-skill-name" />
                    <ui:Label name="passive-desc" text="클릭 한 번에 묻는 양념이 늘어난다." class="kb-skill-desc" />
                </ui:VisualElement>
            </ui:VisualElement>
            <ui:VisualElement name="skill-active" class="kb-card kb-skill kb-skill--active" picking-mode="Ignore">
                <ui:VisualElement class="kb-skill-icon"><ui:Label text="1회" class="kb-skill-icon-text" /></ui:VisualElement>
                <ui:VisualElement class="kb-skill-text">
                    <ui:Label name="active-type" text="액티브 스킬" class="kb-skill-type" />
                    <ui:Label name="active-name" text="양념 폭탄" class="kb-skill-name" />
                    <ui:VisualElement class="kb-keys">
                        <ui:Label text="E" class="kb-key" />
                        <ui:Label text="우클릭" class="kb-key" />
                    </ui:VisualElement>
                </ui:VisualElement>
            </ui:VisualElement>

            <ui:VisualElement name="countdown" class="kb-countdown" picking-mode="Ignore">
                <ui:Label name="countdown-text" text="3" class="kb-countdown-text" />
                <ui:Label name="countdown-sub" text="재료가 쏟아집니다!" class="kb-countdown-sub" />
            </ui:VisualElement>

            <ui:VisualElement name="result-panel" class="kb-center" picking-mode="Ignore">
                <ui:VisualElement class="kb-card-shadow">
                    <ui:VisualElement class="kb-card kb-result">
                        <ui:VisualElement class="kb-ribbon"><ui:Label name="result-title" text="라운드 결과" class="kb-ribbon-text" /></ui:VisualElement>
                        <ui:Label name="result-sub" text="이번 라운드 승리: 플레이어" class="kb-result-sub" />{result_row(0)}{result_row(1)}{result_row(2)}{result_row(3)}
                        <ui:Label name="result-footer" text="" class="kb-result-footer" />
                    </ui:VisualElement>
                </ui:VisualElement>
            </ui:VisualElement>

            <!-- 정산/추첨 중계 화면: 가운데(3D 장독대와 김치전사)를 가리지 않게 위아래로만 띄운다 -->
            <ui:VisualElement name="lottery-panel" class="kb-stage-overlay" picking-mode="Ignore">
                <ui:VisualElement class="kb-stage-top" picking-mode="Ignore">
                    <ui:VisualElement class="kb-ribbon kb-stage-ribbon" picking-mode="Ignore"><ui:Label name="stage-title" text="김치전사의 추첨!" class="kb-ribbon-text" /></ui:VisualElement>
                    <ui:Label name="lottery-jar" text="장독대 속 번호표 12장" class="kb-stage-sub" />
                </ui:VisualElement>
                <ui:VisualElement class="kb-stage-bottom" picking-mode="Ignore">
                    <ui:Label name="stage-caption" text="두근두근..." class="kb-stage-caption" />
                    <ui:VisualElement name="lottery-reveal" class="kb-stage-reveal" picking-mode="Ignore">
                        <ui:VisualElement name="ticket" class="kb-ticket kb-ticket--stage">
                            <ui:Label text="당첨 번호" class="kb-ticket-caption" />
                            <ui:Label name="ticket-number" text="7" class="kb-ticket-number" />
                        </ui:VisualElement>
                        <ui:VisualElement class="kb-card-shadow">
                            <ui:VisualElement class="kb-card kb-stage-card">
                                <ui:Label name="lottery-winner" text="배추도사 님 당첨!" class="kb-lottery-winner" />
                                <ui:VisualElement name="reward" class="kb-reward kb-reward--stage">
                                    <ui:VisualElement name="reward-icon" class="kb-skill-icon"><ui:Label name="reward-icon-text" text="P" class="kb-skill-icon-text" /></ui:VisualElement>
                                    <ui:VisualElement class="kb-skill-text">
                                        <ui:Label name="reward-type" text="다음 라운드 패시브 스킬" class="kb-skill-type" />
                                        <ui:Label name="reward-name" text="불꽃 고무장갑" class="kb-skill-name" />
                                        <ui:Label name="reward-desc" text="클릭 한 번에 묻는 양념이 늘어난다." class="kb-skill-desc" />
                                    </ui:VisualElement>
                                </ui:VisualElement>
                            </ui:VisualElement>
                        </ui:VisualElement>
                    </ui:VisualElement>
                </ui:VisualElement>
            </ui:VisualElement>
        </ui:VisualElement>

        <!-- ============================== 피날레 ============================== -->
        <ui:VisualElement name="screen-finale" class="kb-screen kb-finale" picking-mode="Ignore">
            <ui:VisualElement name="confetti" class="kb-confetti" picking-mode="Ignore" />
            <ui:Label text="최종 우승!" class="kb-finale-label" />
            <ui:Label name="finale-name" text="플레이어" class="kb-finale-name" />
            <ui:Label name="finale-char" text="김장 할머니" class="kb-finale-char" />
            <ui:VisualElement class="kb-finale-actions" picking-mode="Ignore">
                <ui:Label name="finale-wait" text="방장이 다음 진행을 고르는 중..." class="kb-finale-wait" />
                <ui:Button name="btn-finale-lobby" text="대기실로" class="kb-button kb-button--big kb-button--green" />
                <ui:Button name="btn-finale-leave" text="방 나가기" class="kb-button kb-button--big kb-button--steel" />
            </ui:VisualElement>
        </ui:VisualElement>


        <!-- ============================== 캐릭터 선택 ============================== -->
        <ui:VisualElement name="screen-charselect" class="kb-screen kb-cs">
            <ui:VisualElement name="cs-stripes" class="kb-cs-stripes" picking-mode="Ignore" />
            <ui:VisualElement class="kb-cs-glow" picking-mode="Ignore" />
            <ui:VisualElement class="kb-cs-glow-2" picking-mode="Ignore" />
            <ui:VisualElement class="kb-cs-header" picking-mode="Ignore">
                <ui:Label text="캐릭터 선택" class="kb-cs-title" />
                <ui:Label text="좌우 화살표로 넘겨 보고, 마음에 드는 캐릭터를 골라 주세요" class="kb-cs-sub" />
            </ui:VisualElement>
            <ui:VisualElement class="kb-cs-stage" picking-mode="Ignore">
                <ui:Button name="btn-cs-prev" class="kb-button kb-cs-arrow"><ui:VisualElement class="kb-chevron kb-chevron--left kb-cs-chevron" /></ui:Button>
                <ui:VisualElement class="kb-cs-frame-shadow">
                    <ui:VisualElement name="cs-view" class="kb-cs-view">
                        <ui:Label name="cs-index" text="1 / 6" class="kb-cs-index" picking-mode="Ignore" />
                        <ui:Label name="cs-mine" text="내 캐릭터" class="kb-cs-mine" picking-mode="Ignore" />
                        <ui:VisualElement name="cs-taken" class="kb-cs-taken" picking-mode="Ignore">
                            <ui:Label name="cs-taken-text" text="다른 사람이 골랐어요" class="kb-cs-taken-text" picking-mode="Ignore" />
                        </ui:VisualElement>
                        <ui:VisualElement class="kb-cs-plate" picking-mode="Ignore">
                            <ui:VisualElement name="cs-accent" class="kb-cs-accent" picking-mode="Ignore" />
                            <ui:Label name="cs-name" text="김장 할머니" class="kb-cs-name" picking-mode="Ignore" />
                            <ui:Label name="cs-desc" text="뽀글 파마 + 꽃조끼 + 몸빼. 김장 숙련자." class="kb-cs-desc" picking-mode="Ignore" />
                        </ui:VisualElement>
                        <ui:Label text="드래그해서 돌려 보기" class="kb-cs-drag-hint" picking-mode="Ignore" />
                    </ui:VisualElement>
                </ui:VisualElement>
                <ui:Button name="btn-cs-next" class="kb-button kb-cs-arrow"><ui:VisualElement class="kb-chevron kb-chevron--right kb-cs-chevron" /></ui:Button>
            </ui:VisualElement>
            <ui:VisualElement class="kb-cs-footer" picking-mode="Ignore">
                <ui:VisualElement name="cs-dots" class="kb-cs-dots" picking-mode="Ignore">
                    <ui:VisualElement name="cs-dot0" class="kb-cs-dot" />
                    <ui:VisualElement name="cs-dot1" class="kb-cs-dot" />
                    <ui:VisualElement name="cs-dot2" class="kb-cs-dot" />
                    <ui:VisualElement name="cs-dot3" class="kb-cs-dot" />
                    <ui:VisualElement name="cs-dot4" class="kb-cs-dot" />
                    <ui:VisualElement name="cs-dot5" class="kb-cs-dot" />
                </ui:VisualElement>
                <ui:VisualElement class="kb-cs-actions" picking-mode="Ignore">
                    <ui:Button name="btn-cs-close" text="돌아가기" class="kb-button kb-button--steel kb-cs-close" />
                    <ui:Button name="btn-cs-select" text="이 캐릭터로 할래요!" class="kb-button kb-button--big kb-button--green kb-cs-select" />
                </ui:VisualElement>
                <ui:Label text="키보드: A, D 또는 방향키로 넘기기 | Enter 선택 | Esc 돌아가기" class="kb-cs-keys" picking-mode="Ignore" />
            </ui:VisualElement>
        </ui:VisualElement>
        <!-- ============================== 진행 중 / 일시 메뉴 / 오류 ============================== -->
        <ui:VisualElement name="screen-busy" class="kb-screen kb-modal">
            <ui:VisualElement class="kb-card-shadow">
                <ui:VisualElement class="kb-card kb-busy-card">
                    <ui:VisualElement name="spinner" class="kb-spinner" />
                    <ui:Label name="busy-message" text="방 만드는 중..." class="kb-busy-message" />
                    <ui:Button name="btn-cancel" text="취소" class="kb-button kb-button--steel" />
                </ui:VisualElement>
            </ui:VisualElement>
        </ui:VisualElement>

        <ui:VisualElement name="screen-pause" class="kb-screen kb-modal">
            <ui:VisualElement class="kb-card-shadow">
                <ui:VisualElement class="kb-card kb-pause-card">
                    <ui:VisualElement class="kb-ribbon"><ui:Label text="잠깐 쉬기" class="kb-ribbon-text" /></ui:VisualElement>
                    <ui:Button name="btn-resume" text="계속하기" class="kb-button kb-button--green" />
                    <ui:Button name="btn-abort" text="게임 중단 (대기실로)" class="kb-button kb-button--red" />
                    <ui:Button name="btn-pause-leave" text="방 나가기" class="kb-button kb-button--steel" />
                </ui:VisualElement>
            </ui:VisualElement>
        </ui:VisualElement>

        <ui:VisualElement name="screen-fatal" class="kb-screen kb-modal">
            <ui:VisualElement class="kb-card-shadow">
                <ui:VisualElement class="kb-card kb-busy-card">
                    <ui:VisualElement class="kb-ribbon"><ui:Label text="앗!" class="kb-ribbon-text" /></ui:VisualElement>
                    <ui:Label name="fatal-message" text="" class="kb-empty-text" />
                </ui:VisualElement>
            </ui:VisualElement>
        </ui:VisualElement>

        <!-- ============================== 로딩 (맨 위) ============================== -->
        <ui:VisualElement name="screen-loading" class="kb-screen kb-loading">
            <ui:VisualElement name="loading-stripes" class="kb-loading-stripes" picking-mode="Ignore" />
            {LOGO}
            <ui:VisualElement class="kb-loading-bar">
                <ui:VisualElement name="loading-fill" class="kb-loading-fill" />
            </ui:VisualElement>
            <ui:Label name="loading-message" text="김장 준비 중..." class="kb-loading-message" />
            <ui:Label name="loading-tip" text="팁: 남이 거의 다 버무린 배추를 막타로 가로채세요!" class="kb-loading-tip" />
        </ui:VisualElement>

        <ui:VisualElement name="toast" class="kb-toast" picking-mode="Ignore">
            <ui:VisualElement class="kb-toast-box">
                <ui:Label text="!" class="kb-toast-icon" />
                <ui:Label name="toast-text" text="" class="kb-toast-text" />
            </ui:VisualElement>
        </ui:VisualElement>
    </ui:VisualElement>
</ui:UXML>
'''

with open(OUT, "w", encoding="utf-8", newline="\n") as f:
    f.write(UXML)
print("wrote", os.path.normpath(OUT))
