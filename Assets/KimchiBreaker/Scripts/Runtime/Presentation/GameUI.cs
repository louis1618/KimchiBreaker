using System;
using System.Collections.Generic;
using KimchiBreaker.Core;
using KimchiBreaker.Gameplay;
using KimchiBreaker.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 게임 화면(UI Toolkit). 레이아웃은 Resources/KimchiBreaker/UI/GameUI.uxml, 스타일은 KimchiUI.uss.
    /// 화면은 게임 로직을 직접 바꾸지 않고 <see cref="NetworkSession"/> 과 <see cref="MatchNetwork"/> 의 공개 API 만 호출한다.
    /// 매 프레임 현재 상태를 읽어 화면에 반영한다(값이 바뀔 때만 실제로 갱신).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameUI : MonoBehaviour
    {
        const string k_UiFolder = "KimchiBreaker/UI/";
        const float k_ToastSeconds = 4f;

        static readonly string[] s_Tips =
        {
            "팁: 남이 거의 다 버무린 배추를 막타로 가로채세요!",
            "팁: 김치 1개는 번호표 1장. 많이 모을수록 추첨 당첨 확률이 올라가요.",
            "팁: 하위권도 번호표 한 장이면 역전 스킬을 노릴 수 있어요.",
            "팁: 고춧가루 스킬은 한 번뿐! 막판 역전에 아껴 두세요.",
        };

        static readonly string[] s_Screens =
        {
            "screen-loading", "screen-menu", "screen-busy", "screen-lobby", "screen-charselect", "screen-hud", "screen-finale", "screen-pause", "screen-fatal",
        };

        // ------------------------------------------------------------------ 외부(GameBootstrap) 연결

        /// <summary>로딩 화면 표시 여부와 진행도(0~1).</summary>
        public bool Loading { get; set; } = true;

        public float LoadingProgress { get; set; }

        public string LoadingMessage { get; set; } = "김장 준비 중...";

        public void Initialize(NetworkSession session, CameraDirector cameraDirector)
        {
            m_Session = session;
            m_Camera = cameraDirector;
            if (m_Nickname != null && session != null)
            {
                m_Nickname.SetValueWithoutNotify(session.Nickname);
            }
        }

        // ------------------------------------------------------------------ 상태

        NetworkSession m_Session;
        CameraDirector m_Camera;
        UIDocument m_Document;
        PanelSettings m_PanelSettings;
        VisualElement m_Root;
        readonly Dictionary<string, VisualElement> m_ScreensByName = new Dictionary<string, VisualElement>();
        readonly Queue<Action> m_Deferred = new Queue<Action>();
        readonly List<UnityEngine.Object> m_Owned = new List<UnityEngine.Object>();

        // 메뉴
        TextField m_Nickname;
        TextField m_JoinCode;
        TextField m_IpAddress;
        bool m_CreatePrivate;
        bool m_AllowLan;
        bool m_RoomsLoading;
        bool m_RoomsRequested;
        List<RoomListing> m_Rooms = new List<RoomListing>();
        bool m_RoomsDirty = true;

        // 공용
        string m_ShownError = string.Empty;
        float m_ToastUntil;
        MatchEndReason m_ShownEndReason;
        float m_SpinnerAngle;
        int m_TipIndex;
        float m_TipTimer;
        float m_LoadingFadeUntil = -1f;

        // 인게임
        readonly int[] m_LastKimchi = { -1, -1, -1, -1 };
        readonly float[] m_BumpUntil = new float[4];
        readonly string[] m_PipsKey = new string[4];
        readonly string[] m_RowPipsKey = new string[4];
        int m_LocalKimchi = -1;
        float m_PopUntil;
        float m_HitUntil;
        int m_LastCountdown = -1;
        readonly List<Label> m_NameTags = new List<Label>();
        readonly List<ConfettiPiece> m_Confetti = new List<ConfettiPiece>();
        bool m_FinaleActive;

        // 캐릭터 선택 화면
        CharacterShowcase m_Showcase;
        bool m_CsOpen;
        bool m_CsAutoOpened;
        int m_CsIndex;
        int m_CsPending = -1;
        float m_CsPendingUntil;
        float m_CsCloseAt = -1f;
        bool m_CsDragging;
        float m_CsPointerX;

        struct ConfettiPiece
        {
            public VisualElement Element;
            public Vector2 Position;
            public Vector2 Velocity;
            public float Spin;
        }

        // ------------------------------------------------------------------ 생성

        void Awake()
        {
            EnsureEventSystem();

            var documentObject = new GameObject("UIDocument");
            documentObject.SetActive(false);
            documentObject.transform.SetParent(transform, false);
            m_Document = documentObject.AddComponent<UIDocument>();

            m_PanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            m_PanelSettings.name = "KimchiBreakerPanel";
            m_PanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            m_PanelSettings.referenceResolution = new Vector2Int(1920, 1080);
            m_PanelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            m_PanelSettings.match = 0.5f;
            m_PanelSettings.sortingOrder = 100;
            m_PanelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(k_UiFolder + "KimchiTheme");
            m_Owned.Add(m_PanelSettings);

            var tree = Resources.Load<VisualTreeAsset>(k_UiFolder + "GameUI");
            if (tree == null)
            {
                Debug.LogError("[KimchiBreaker] UI 레이아웃(Resources/KimchiBreaker/UI/GameUI.uxml)을 찾을 수 없습니다.");
            }

            m_Document.panelSettings = m_PanelSettings;
            m_Document.visualTreeAsset = tree;
            documentObject.SetActive(true);

            m_Root = m_Document.rootVisualElement;
            BindElements();
            PlayerAvatar.LocalHitPerformed += HandleLocalHit;
        }

        void OnDestroy()
        {
            PlayerAvatar.LocalHitPerformed -= HandleLocalHit;
            DestroyShowcase();
            foreach (UnityEngine.Object owned in m_Owned)
            {
                if (owned != null)
                {
                    Destroy(owned);
                }
            }

            m_Owned.Clear();
        }

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>UI 입력(클릭, 글자 입력)을 받기 위한 이벤트 시스템. 이미 있으면 그대로 쓴다.</summary>
        static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
            {
                return;
            }

            var go = new GameObject("EventSystem");
            DontDestroyOnLoad(go);
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        // ------------------------------------------------------------------ 요소 찾기/연결

        T Q<T>(string name) where T : VisualElement, new()
        {
            T element = m_Root?.Q<T>(name);
            if (element == null)
            {
                Debug.LogWarning($"[KimchiBreaker] UI 요소 '{name}' 을 찾을 수 없습니다(레이아웃 파일 확인).");
                element = new T(); // 화면에 붙지 않은 빈 요소: 이후 코드가 null 검사 없이 동작하게
            }

            return element;
        }

        VisualElement E(string name) => Q<VisualElement>(name);

        Label L(string name) => Q<Label>(name);

        Button B(string name, Action onClick)
        {
            Button button = Q<Button>(name);
            button.focusable = false; // 키보드(스페이스/엔터)로 버튼이 눌리지 않게: 게임 조작과 겹치지 않도록
            if (onClick != null)
            {
                button.clicked += () => Defer(onClick);
            }

            return button;
        }

        void BindElements()
        {
            foreach (string screen in s_Screens)
            {
                m_ScreensByName[screen] = E(screen);
            }

            // 메뉴
            m_Nickname = Q<TextField>("nickname");
            m_Nickname.maxLength = 24;
            m_Nickname.RegisterCallback<FocusOutEvent>(_ => Defer(ApplyNickname));
            m_JoinCode = Q<TextField>("join-code");
            m_JoinCode.maxLength = 16;
            m_IpAddress = Q<TextField>("ip-address");
            m_IpAddress.maxLength = 40;
            m_IpAddress.SetValueWithoutNotify("127.0.0.1");
            B("vis-public", () => m_CreatePrivate = false);
            B("vis-private", () => m_CreatePrivate = true);
            B("btn-create", () => { ApplyNickname(); m_Session?.CreateOnlineRoom(m_CreatePrivate); });
            B("btn-join", () => { ApplyNickname(); m_Session?.JoinOnlineByCode(m_JoinCode.value); });
            B("btn-refresh", RefreshRooms);
            B("btn-lan", () => m_AllowLan = !m_AllowLan);
            B("btn-host-direct", () => { ApplyNickname(); m_Session?.HostDirect(m_AllowLan); });
            B("btn-join-ip", () => { ApplyNickname(); m_Session?.JoinDirect(m_IpAddress.value); });

            // 진행 중 / 일시 메뉴
            B("btn-cancel", () => m_Session?.Leave());
            B("btn-resume", () => LocalControl.MenuOpen = false);
            B("btn-abort", () => { LocalControl.MenuOpen = false; MatchNetwork.Instance?.RequestAbort(); });
            B("btn-pause-leave", () => { LocalControl.MenuOpen = false; m_Session?.Leave(); });

            // 대기실
            B("btn-copy", () =>
            {
                if (m_Session != null && m_Session.RoomCode.Length > 0)
                {
                    GUIUtility.systemCopyBuffer = m_Session.RoomCode;
                    ShowToast("방 코드를 복사했어요!");
                }
            });
            B("btn-char-open", OpenCharacterSelect);
            B("btn-wins-minus", () => StepSettings(-1, 0));
            B("btn-wins-plus", () => StepSettings(1, 0));
            B("btn-time-minus", () => StepSettings(0, -15));
            B("btn-time-plus", () => StepSettings(0, 15));
            B("btn-start", PressStartOrReady);
            B("btn-leave", () => m_Session?.Leave());

            // 캐릭터 선택
            B("btn-cs-prev", () => BrowseCharacter(-1));
            B("btn-cs-next", () => BrowseCharacter(1));
            B("btn-cs-select", ConfirmCharacter);
            B("btn-cs-close", () => CloseCharacterSelect());
            BindShowcaseDrag(E("cs-view"));

            // 피날레
            B("btn-finale-lobby", () => MatchNetwork.Instance?.RequestReturnToLobby());
            B("btn-finale-leave", () => m_Session?.Leave());

            ApplyLoadingStripes();
            L("loading-tip").text = s_Tips[0];
        }

        /// <summary>로딩 화면 배경의 사선 줄무늬(김장포대 짜임 느낌). 텍스처를 코드로 만든다.</summary>
        void ApplyLoadingStripes()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool stripe = ((x + y) % 32) < 14;
                    pixels[y * size + x] = stripe ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            m_Owned.Add(texture);

            foreach (string name in new[] { "loading-stripes", "cs-stripes" })
            {
                VisualElement stripes = E(name);
                stripes.style.backgroundImage = Background.FromTexture2D(texture);
                stripes.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.Repeat);
                stripes.style.backgroundSize = new BackgroundSize(new Length(size), new Length(size));
            }
        }

        // ------------------------------------------------------------------ 매 프레임

        void Defer(Action action)
        {
            if (action != null && m_Deferred.Count < 16)
            {
                m_Deferred.Enqueue(action);
            }
        }

        void Update()
        {
            while (m_Deferred.Count > 0)
            {
                Action action = m_Deferred.Dequeue();
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }

            UpdateMenuToggle();
            UpdateCursor();
            if (m_Root == null)
            {
                return;
            }

            try
            {
                Refresh(Time.unscaledDeltaTime);
            }
            catch (Exception exception)
            {
                // 화면 갱신 오류가 게임을 멈추지 않게 한다
                Debug.LogException(exception);
            }
        }

        void Refresh(float deltaTime)
        {
            float now = Time.unscaledTime;
            UpdateToast(now);

            if (Loading || m_LoadingFadeUntil < 0f || m_LoadingFadeUntil > now)
            {
                ShowOnly("screen-loading");
                UpdateLoading(deltaTime, now);
                return;
            }

            if (m_Session == null)
            {
                ShowOnly();
                return;
            }

            if (m_Session.FatalError.Length > 0)
            {
                ShowOnly("screen-fatal");
                SetText(L("fatal-message"), "게임을 시작할 수 없습니다.\n" + m_Session.FatalError);
                return;
            }

            ShowSessionError();
            if (m_Session.Status != SessionStatus.InRoom)
            {
                // 방을 나가면 다음 입장 때 다시 선택 화면을 띄우고, 3D 무대는 메모리에서 내린다.
                m_CsAutoOpened = false;
                CloseCharacterSelect();
                DestroyShowcase();
            }

            switch (m_Session.Status)
            {
                case SessionStatus.Offline:
                    ShowOnly("screen-menu");
                    UpdateMenu();
                    break;
                case SessionStatus.Busy:
                    ShowOnly("screen-menu", "screen-busy");
                    UpdateMenu();
                    UpdateBusy(m_Session.BusyMessage, deltaTime);
                    break;
                case SessionStatus.InRoom:
                    UpdateRoom(deltaTime, now);
                    break;
            }
        }

        void ShowOnly(params string[] visible)
        {
            foreach (KeyValuePair<string, VisualElement> pair in m_ScreensByName)
            {
                SetVisible(pair.Value, Array.IndexOf(visible, pair.Key) >= 0);
            }
        }

        static void SetVisible(VisualElement element, bool visible)
        {
            DisplayStyle display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.resolvedStyle.display != display || element.style.display.keyword != StyleKeyword.Undefined)
            {
                element.style.display = display;
            }
        }

        static void SetText(TextElement element, string text)
        {
            if (element.text != text)
            {
                element.text = text;
            }
        }

        static void SetClass(VisualElement element, string className, bool enabled)
        {
            element.EnableInClassList(className, enabled);
        }

        // ------------------------------------------------------------------ 로딩

        void UpdateLoading(float deltaTime, float now)
        {
            E("loading-fill").style.width = Length.Percent(Mathf.Clamp01(Loading ? LoadingProgress : 1f) * 100f);
            SetText(L("loading-message"), LoadingMessage);
            m_TipTimer += deltaTime;
            if (m_TipTimer > 3f)
            {
                m_TipTimer = 0f;
                m_TipIndex = (m_TipIndex + 1) % s_Tips.Length;
                SetText(L("loading-tip"), s_Tips[m_TipIndex]);
            }

            if (!Loading && m_LoadingFadeUntil < 0f)
            {
                m_LoadingFadeUntil = now + 0.35f; // 끝나면 잠깐 꽉 찬 막대를 보여 준 뒤 넘어간다
            }
        }

        // ------------------------------------------------------------------ 알림

        void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            SetText(L("toast-text"), message);
            m_ToastUntil = Time.unscaledTime + k_ToastSeconds;
            SetClass(E("toast"), "kb-toast--show", true);
        }

        void UpdateToast(float now)
        {
            if (m_ToastUntil > 0f && now > m_ToastUntil)
            {
                m_ToastUntil = 0f;
                SetClass(E("toast"), "kb-toast--show", false);
            }
        }

        void ShowSessionError()
        {
            string error = m_Session.LastError;
            if (error.Length > 0 && error != m_ShownError)
            {
                // 미연결 안내는 메뉴 안에 계속 보이므로 알림으로 띄우지 않는다
                if (error != NetworkSession.NotLinkedMessage)
                {
                    ShowToast(error);
                }

                m_ShownError = error;
            }
            else if (error.Length == 0)
            {
                m_ShownError = string.Empty;
            }
        }

        // ------------------------------------------------------------------ 메인 메뉴

        void ApplyNickname()
        {
            if (m_Session != null && m_Session.Nickname != m_Nickname.value)
            {
                m_Session.SetNickname(m_Nickname.value);
                m_Nickname.SetValueWithoutNotify(m_Session.Nickname);
            }
        }

        void UpdateMenu()
        {
            bool online = NetworkSession.OnlineServicesLinked;
            bool idle = m_Session.Status == SessionStatus.Offline;
            SetClass(Q<Button>("vis-public"), "kb-seg--on", !m_CreatePrivate);
            SetClass(Q<Button>("vis-private"), "kb-seg--on", m_CreatePrivate);
            Q<Button>("btn-create").SetEnabled(online && idle);
            Q<Button>("btn-join").SetEnabled(online && idle);
            Q<Button>("btn-refresh").SetEnabled(online && idle && !m_RoomsLoading);

            Label notice = L("online-notice");
            SetVisible(notice, !online);
            if (!online)
            {
                SetText(notice, NetworkSession.NotLinkedMessage);
            }

            SetVisible(E("dev-section"), NetworkSession.DirectConnectAllowed);
            SetText(Q<Button>("btn-lan"), m_AllowLan ? "같은 네트워크 허용: 켬" : "같은 네트워크 허용: 끔");

            if (online && idle && !m_RoomsRequested)
            {
                m_RoomsRequested = true;
                RefreshRooms(); // 메뉴에 처음 들어오면 한 번 불러온다
            }

            if (m_RoomsDirty)
            {
                m_RoomsDirty = false;
                RebuildRoomList();
            }
        }

        async void RefreshRooms()
        {
            // async void 는 예외가 밖으로 새면 안 되므로 전체를 감싼다.
            if (m_RoomsLoading || m_Session == null || !NetworkSession.OnlineServicesLinked)
            {
                return;
            }

            m_RoomsLoading = true;
            m_RoomsDirty = true;
            try
            {
                m_Rooms = await m_Session.QueryRoomsAsync() ?? new List<RoomListing>();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                m_Rooms = new List<RoomListing>();
            }
            finally
            {
                m_RoomsLoading = false;
                m_RoomsDirty = true;
            }
        }

        void RebuildRoomList()
        {
            ScrollView list = Q<ScrollView>("room-list");
            list.Clear();
            foreach (RoomListing room in m_Rooms)
            {
                var row = new VisualElement();
                row.AddToClassList("kb-room");
                var name = new Label(room.Name);
                name.AddToClassList("kb-room-name");
                var count = new Label($"{room.Players}/{room.MaxPlayers}");
                count.AddToClassList("kb-room-count");
                string id = room.Id;
                var join = new Button(() => Defer(() => { ApplyNickname(); m_Session?.JoinOnlineById(id); })) { text = "참가", focusable = false };
                join.AddToClassList("kb-button");
                join.AddToClassList("kb-button--small");
                join.AddToClassList("kb-button--green");
                row.Add(name);
                row.Add(count);
                row.Add(join);
                list.Add(row);
            }

            bool empty = m_Rooms.Count == 0;
            SetVisible(list, !empty);
            SetVisible(E("room-empty"), empty);
            SetText(L("room-empty-text"), m_RoomsLoading
                ? "방 목록을 불러오는 중..."
                : NetworkSession.OnlineServicesLinked
                    ? "아직 열린 김장판이 없어요.\n직접 방을 만들어 보세요!"
                    : "온라인 연결 후에\n공개 방을 볼 수 있어요.");
        }

        // ------------------------------------------------------------------ 진행 중

        void UpdateBusy(string message, float deltaTime)
        {
            SetText(L("busy-message"), string.IsNullOrEmpty(message) ? "잠시만 기다려 주세요..." : message);
            m_SpinnerAngle = (m_SpinnerAngle + deltaTime * 360f) % 360f;
            E("spinner").style.rotate = new Rotate(new Angle(m_SpinnerAngle, AngleUnit.Degree));
        }

        // ------------------------------------------------------------------ 방 안

        void UpdateRoom(float deltaTime, float now)
        {
            m_RoomsRequested = false; // 메뉴로 돌아가면 다시 목록을 불러온다
            MatchNetwork match = MatchNetwork.Instance;
            if (match == null || !match.IsSpawned)
            {
                ShowOnly("screen-busy");
                UpdateBusy("방 정보를 받는 중...", deltaTime);
                return;
            }

            MatchSnapshot snapshot = match.Snapshot;
            TrackEndReason(snapshot);
            bool paused = LocalControl.MenuOpen;

            switch (snapshot.Phase)
            {
                case MatchPhase.Lobby:
                    UpdateLobby(match, snapshot);
                    if (!m_CsAutoOpened && match.TryGetLocalPlayer(out _))
                    {
                        m_CsAutoOpened = true; // 방에 들어오면 한 번 자동으로 캐릭터 선택 화면을 연다
                        OpenCharacterSelect();
                    }

                    if (m_CsOpen)
                    {
                        ShowOnly("screen-lobby", "screen-charselect");
                        UpdateCharacterSelect(match, snapshot, now);
                    }
                    else
                    {
                        ShowOnly("screen-lobby", paused ? "screen-pause" : null);
                    }

                    SetFinaleActive(false);
                    break;
                case MatchPhase.Finale:
                    CloseCharacterSelect();
                    ShowOnly("screen-finale", paused ? "screen-pause" : null);
                    UpdateFinale(match, snapshot, deltaTime);
                    break;
                default:
                    CloseCharacterSelect(); // 게임이 시작되면 선택 화면을 닫는다
                    ShowOnly("screen-hud", paused ? "screen-pause" : null);
                    UpdateHud(match, snapshot, now);
                    SetFinaleActive(false);
                    break;
            }

            SetVisible(Q<Button>("btn-abort"), match.IsLocalHost && snapshot.Phase != MatchPhase.Lobby);
            SetText(Q<Button>("btn-pause-leave"), match.IsLocalHost ? "방 닫기" : "방 나가기");
        }

        void TrackEndReason(MatchSnapshot snapshot)
        {
            if (snapshot.Phase != MatchPhase.Lobby)
            {
                m_ShownEndReason = MatchEndReason.None;
                return;
            }

            if (snapshot.LastEndReason == m_ShownEndReason)
            {
                return;
            }

            m_ShownEndReason = snapshot.LastEndReason;
            switch (snapshot.LastEndReason)
            {
                case MatchEndReason.NotEnoughPlayers:
                    ShowToast("인원이 부족해 게임이 중단되었습니다.");
                    break;
                case MatchEndReason.HostAborted:
                    ShowToast("방장이 게임을 중단했습니다.");
                    break;
            }
        }

        static PlayerSlot?[] SlotsBySeat(MatchSnapshot snapshot)
        {
            var bySeat = new PlayerSlot?[GameRules.MaxPlayers];
            for (int i = 0; i < MatchSnapshot.SlotCount; i++)
            {
                if (snapshot.TryGetSlot(i, out PlayerSlot slot))
                {
                    bySeat[slot.Seat] = slot;
                }
            }

            return bySeat;
        }

        // ------------------------------------------------------------------ 대기실

        void UpdateLobby(MatchNetwork match, MatchSnapshot snapshot)
        {
            bool isHost = match.IsLocalHost;
            ulong me = match.NetworkManager.LocalClientId;

            bool hasCode = m_Session.RoomCode.Length > 0;
            SetText(L("room-code"), hasCode ? m_Session.RoomCode : "직접 연결");
            SetVisible(Q<Button>("btn-copy"), hasCode);
            Label badge = L("room-badge");
            SetText(badge, !hasCode ? $"포트 {NetworkSession.DirectPort}" : m_Session.IsPrivateRoom ? "비공개 방" : "공개 방");
            SetClass(badge, "kb-badge--private", !hasCode || m_Session.IsPrivateRoom);

            // 좌석: 스냅숏 칸 순서가 아니라 좌석 번호 기준으로 배치한다
            PlayerSlot?[] bySeat = SlotsBySeat(snapshot);
            for (int seat = 0; seat < GameRules.MaxPlayers; seat++)
            {
                string p = "seat" + seat;
                bool occupied = bySeat[seat].HasValue;
                SetClass(E(p), "kb-seat--empty", !occupied);
                SetVisible(E(p + "-band"), occupied);
                SetVisible(E(p + "-body"), occupied);
                SetVisible(L(p + "-empty"), !occupied);
                if (!occupied)
                {
                    SetClass(E(p), "kb-seat--me", false);
                    continue;
                }

                PlayerSlot slot = bySeat[seat].Value;
                bool isSlotHost = slot.ClientId == snapshot.HostClientId;
                E(p + "-band").style.backgroundColor = AvatarVisuals.SeatColor(seat);
                SetText(L(p + "-name"), slot.DisplayName);
                SetText(L(p + "-char"), slot.Profile.DisplayName);
                SetVisible(L(p + "-host"), isSlotHost);
                SetVisible(L(p + "-me"), slot.ClientId == me);
                SetClass(E(p), "kb-seat--me", slot.ClientId == me);
                Label ready = L(p + "-ready");
                SetText(ready, isSlotHost ? "방장" : slot.Ready ? "준비 완료" : "대기 중");
                SetClass(ready, "kb-ready--on", slot.Ready);
            }

            if (match.TryGetLocalPlayer(out PlayerSlot mine))
            {
                SetText(L("char-name"), mine.Profile.DisplayName);
                SetText(L("char-desc"), mine.Profile.Description);
                E("char-swatch").style.backgroundColor = AccentColor(mine.Profile);
            }

            SetText(L("wins-value"), $"{snapshot.TargetWins}승");
            SetText(L("time-value"), $"{snapshot.RoundSeconds}초");
            Q<Button>("btn-wins-minus").SetEnabled(isHost && snapshot.TargetWins > GameRules.MinTargetWins);
            Q<Button>("btn-wins-plus").SetEnabled(isHost && snapshot.TargetWins < GameRules.MaxTargetWins);
            Q<Button>("btn-time-minus").SetEnabled(isHost && snapshot.RoundSeconds > GameRules.MinRoundSeconds);
            Q<Button>("btn-time-plus").SetEnabled(isHost && snapshot.RoundSeconds < GameRules.MaxRoundSeconds);

            Button start = Q<Button>("btn-start");
            Label hint = L("start-hint");
            if (isHost)
            {
                bool canStart = match.CanLocalHostStart(out string reason);
                SetText(start, "김장 시작!");
                start.SetEnabled(canStart);
                SetText(hint, canStart ? "모두 준비됐어요!" : reason);
            }
            else
            {
                SetText(start, mine.Ready ? "준비 취소" : "준비 완료!");
                start.SetEnabled(true);
                SetText(hint, mine.Ready ? "방장이 시작하면 바로 김장이 시작됩니다" : "준비 버튼을 눌러 주세요");
            }

            SetText(Q<Button>("btn-leave"), isHost ? "방 닫기" : "방 나가기");
        }

        void PressStartOrReady()
        {
            MatchNetwork match = MatchNetwork.Instance;
            if (match == null)
            {
                return;
            }

            if (match.IsLocalHost)
            {
                match.RequestStart();
            }
            else if (match.TryGetLocalPlayer(out PlayerSlot me))
            {
                match.RequestSetReady(!me.Ready);
            }
        }

        void StepSettings(int wins, int seconds)
        {
            MatchNetwork match = MatchNetwork.Instance;
            if (match == null || !match.IsLocalHost)
            {
                return;
            }

            MatchSnapshot snapshot = match.Snapshot;
            match.RequestSettings(
                Mathf.Clamp(snapshot.TargetWins + wins, GameRules.MinTargetWins, GameRules.MaxTargetWins),
                Mathf.Clamp(snapshot.RoundSeconds + seconds, GameRules.MinRoundSeconds, GameRules.MaxRoundSeconds));
        }

        static Color AccentColor(CharacterProfile profile)
        {
            uint rgb = profile.AccentRgb;
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
        }

        // ------------------------------------------------------------------ 캐릭터 선택 화면

        void OpenCharacterSelect()
        {
            MatchNetwork match = MatchNetwork.Instance;
            if (m_CsOpen || match == null || !match.IsSpawned || match.Snapshot.Phase != MatchPhase.Lobby ||
                !match.TryGetLocalPlayer(out PlayerSlot me))
            {
                return;
            }

            LocalControl.MenuOpen = false;
            if (m_Showcase == null)
            {
                m_Showcase = CharacterShowcase.Create();
                E("cs-view").style.backgroundImage = Background.FromRenderTexture(m_Showcase.Texture);
            }

            m_CsOpen = true;
            m_CsPending = -1;
            m_CsCloseAt = -1f;
            m_CsIndex = CharacterCatalog.IsValid(me.Character) ? me.Character : 0;
            m_Showcase.SetActive(true);
            m_Showcase.Show(m_CsIndex);
            PlaySwap(0);
        }

        void CloseCharacterSelect()
        {
            if (!m_CsOpen)
            {
                return;
            }

            m_CsOpen = false;
            m_CsPending = -1;
            m_CsCloseAt = -1f;
            m_CsDragging = false;
            if (m_Showcase != null)
            {
                m_Showcase.EndDrag();
                m_Showcase.SetActive(false);
            }
        }

        void DestroyShowcase()
        {
            if (m_Showcase != null)
            {
                E("cs-view").style.backgroundImage = StyleKeyword.Null;
                Destroy(m_Showcase.gameObject);
                m_Showcase = null;
            }
        }

        /// <summary>화살표로 한 칸씩 넘긴다(내 화면에서만 바뀌고, 선택 버튼을 눌러야 서버에 요청한다).</summary>
        void BrowseCharacter(int step)
        {
            if (!m_CsOpen || m_CsPending >= 0 || m_CsCloseAt >= 0f)
            {
                return;
            }

            int count = CharacterCatalog.PlayableCount;
            m_CsIndex = ((m_CsIndex + step) % count + count) % count;
            m_Showcase?.Show(m_CsIndex);
            PlaySwap(step);
        }

        /// <summary>이름/설명이 화살표 방향에서 미끄러져 들어오게 한다.</summary>
        void PlaySwap(int step)
        {
            string from = step < 0 ? "kb-cs-swap-left" : "kb-cs-swap-right";
            foreach (string name in new[] { "cs-name", "cs-desc" })
            {
                VisualElement element = E(name);
                element.RemoveFromClassList("kb-cs-swap-left");
                element.RemoveFromClassList("kb-cs-swap-right");
                element.AddToClassList(from);
                element.schedule.Execute(() => element.RemoveFromClassList(from)).StartingIn(30);
            }
        }

        void ConfirmCharacter()
        {
            MatchNetwork match = MatchNetwork.Instance;
            if (!m_CsOpen || m_CsPending >= 0 || m_CsCloseAt >= 0f || match == null || !match.TryGetLocalPlayer(out PlayerSlot me))
            {
                return;
            }

            if (me.Character == m_CsIndex)
            {
                m_Showcase?.Celebrate();
                m_CsCloseAt = Time.unscaledTime + 0.6f;
                return;
            }

            if (match.IsCharacterTakenByOther(m_CsIndex))
            {
                ShowToast("이미 다른 사람이 고른 캐릭터예요.");
                return;
            }

            match.RequestCharacter(m_CsIndex);
            m_CsPending = m_CsIndex;
            m_CsPendingUntil = Time.unscaledTime + 3f;
        }

        void UpdateCharacterSelect(MatchNetwork match, MatchSnapshot snapshot, float now)
        {
            if (!match.TryGetLocalPlayer(out PlayerSlot me))
            {
                CloseCharacterSelect();
                return;
            }

            UpdateCharacterSelectKeys();
            if (!m_CsOpen)
            {
                return;
            }

            // 서버가 선택을 받아 주면 환호 후 닫고, 동시에 다른 사람이 먼저 골랐으면 알려 준다.
            if (m_CsPending >= 0)
            {
                if (me.Character == m_CsPending)
                {
                    m_CsPending = -1;
                    m_Showcase?.Celebrate();
                    m_CsCloseAt = now + 1.1f;
                }
                else if (now > m_CsPendingUntil || match.IsCharacterTakenByOther(m_CsPending))
                {
                    m_CsPending = -1;
                    ShowToast("아쉽게도 다른 사람이 먼저 골랐어요!");
                }
            }

            if (m_CsCloseAt >= 0f && now >= m_CsCloseAt)
            {
                CloseCharacterSelect();
                return;
            }

            int count = CharacterCatalog.PlayableCount;
            CharacterProfile profile = CharacterCatalog.Get(m_CsIndex);
            SetText(L("cs-index"), $"{m_CsIndex + 1} / {count}");
            SetText(L("cs-name"), profile.DisplayName);
            SetText(L("cs-desc"), profile.Description);
            E("cs-accent").style.backgroundColor = AccentColor(profile);

            string owner = null;
            for (int i = 0; i < MatchSnapshot.SlotCount; i++)
            {
                if (snapshot.TryGetSlot(i, out PlayerSlot slot) && slot.ClientId != me.ClientId && slot.Character == m_CsIndex)
                {
                    owner = slot.DisplayName;
                    break;
                }
            }

            bool taken = owner != null;
            bool isMine = me.Character == m_CsIndex;
            SetVisible(E("cs-taken"), taken);
            SetVisible(L("cs-mine"), isMine && !taken);
            if (taken)
            {
                SetText(L("cs-taken-text"), $"{owner} 님이 골랐어요");
            }

            Button select = Q<Button>("btn-cs-select");
            bool busy = m_CsPending >= 0 || m_CsCloseAt >= 0f;
            SetText(select, m_CsCloseAt >= 0f ? "결정!" : m_CsPending >= 0 ? "고르는 중..." : taken ? "선택할 수 없어요" : isMine ? "이대로 할게요!" : "이 캐릭터로 할래요!");
            select.SetEnabled(!taken && !busy);
            Q<Button>("btn-cs-prev").SetEnabled(!busy);
            Q<Button>("btn-cs-next").SetEnabled(!busy);

            for (int i = 0; i < count && i < 6; i++)
            {
                VisualElement dot = E("cs-dot" + i);
                SetClass(dot, "kb-cs-dot--active", i == m_CsIndex);
                SetClass(dot, "kb-cs-dot--mine", i == me.Character);
                SetClass(dot, "kb-cs-dot--taken", i != me.Character && match.IsCharacterTakenByOther(i));
            }
        }

        void UpdateCharacterSelectKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame)
            {
                BrowseCharacter(-1);
            }
            else if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)
            {
                BrowseCharacter(1);
            }
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)
            {
                ConfirmCharacter();
            }
        }

        /// <summary>무대 칸을 마우스로 끌면 캐릭터가 돈다.</summary>
        void BindShowcaseDrag(VisualElement view)
        {
            view.RegisterCallback<PointerDownEvent>(e =>
            {
                m_CsDragging = true;
                m_CsPointerX = e.position.x;
                view.CapturePointer(e.pointerId);
            });
            view.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!m_CsDragging || !view.HasPointerCapture(e.pointerId))
                {
                    return;
                }

                float delta = e.position.x - m_CsPointerX;
                m_CsPointerX = e.position.x;
                m_Showcase?.Drag(delta);
            });
            view.RegisterCallback<PointerUpEvent>(e =>
            {
                if (view.HasPointerCapture(e.pointerId))
                {
                    view.ReleasePointer(e.pointerId);
                }

                m_CsDragging = false;
                m_Showcase?.EndDrag();
            });
            view.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                m_CsDragging = false;
                m_Showcase?.EndDrag();
            });
        }

        // ------------------------------------------------------------------ 인게임 HUD

        void UpdateHud(MatchNetwork match, MatchSnapshot snapshot, float now)
        {
            ulong me = match.NetworkManager.LocalClientId;
            float remaining = snapshot.GetRemainingSeconds(match.ServerNow);

            // 상단: 플레이어 칩(좌석 순: 0,1 왼쪽 / 2,3 오른쪽)
            PlayerSlot?[] bySeat = SlotsBySeat(snapshot);
            for (int seat = 0; seat < GameRules.MaxPlayers; seat++)
            {
                string p = "chip" + seat;
                VisualElement chip = E(p);
                SetVisible(chip, bySeat[seat].HasValue);
                if (!bySeat[seat].HasValue)
                {
                    m_LastKimchi[seat] = -1;
                    continue;
                }

                PlayerSlot slot = bySeat[seat].Value;
                E(p + "-band").style.backgroundColor = AvatarVisuals.SeatColor(seat);
                SetText(L(p + "-name"), slot.DisplayName);
                SetClass(chip, "kb-chip--me", slot.ClientId == me);
                Label kimchi = L(p + "-kimchi");
                SetText(kimchi, slot.RoundKimchi.ToString());
                if (m_LastKimchi[seat] >= 0 && slot.RoundKimchi > m_LastKimchi[seat])
                {
                    m_BumpUntil[seat] = now + 0.15f;
                }

                m_LastKimchi[seat] = slot.RoundKimchi;
                SetClass(kimchi, "kb-chip-kimchi--bump", now < m_BumpUntil[seat]);
                SetPips(E(p + "-pips"), ref m_PipsKey[seat], slot.Wins, snapshot.TargetWins);
            }

            // 타이머
            VisualElement timer = E("timer");
            Label timerText = L("timer-text");
            switch (snapshot.Phase)
            {
                case MatchPhase.RoundIntro:
                    SetText(timerText, FormatTime(snapshot.RoundSeconds));
                    SetClass(timer, "kb-timer--danger", false);
                    break;
                case MatchPhase.RoundPlaying:
                    SetText(timerText, FormatTime(Mathf.CeilToInt(Mathf.Max(0f, remaining))));
                    SetClass(timer, "kb-timer--danger", remaining <= 10f);
                    break;
                default:
                    SetText(timerText, snapshot.Phase == MatchPhase.Lottery ? "추첨" : snapshot.Phase == MatchPhase.RoundSettlement ? "정산" : "결과");
                    SetClass(timer, "kb-timer--danger", false);
                    break;
            }

            SetText(L("round-label"), $"{snapshot.RoundNumber} 라운드 | {snapshot.TargetWins}승 선승");

            bool playing = snapshot.Phase == MatchPhase.RoundPlaying;
            SetVisible(E("crosshair"), playing);
            SetClass(E("crosshair"), "kb-crosshair--hit", now < m_HitUntil);

            // 내 김치 획득 알림
            match.TryGetLocalPlayer(out PlayerSlot mine);
            if (playing && m_LocalKimchi >= 0 && mine.RoundKimchi > m_LocalKimchi)
            {
                SetText(L("kimchi-pop"), $"+{mine.RoundKimchi - m_LocalKimchi} 김치!");
                m_PopUntil = now + 0.25f;
            }

            m_LocalKimchi = mine.RoundKimchi;
            SetClass(L("kimchi-pop"), "kb-kimchi-pop--show", now < m_PopUntil);

            // 스킬 카드(라운드 시작 연출과 진행 중에만)
            bool roundActive = playing || snapshot.Phase == MatchPhase.RoundIntro;
            SetVisible(E("skill-passive"), roundActive && SkillCatalog.IsPassive(mine.Skill));
            SetVisible(E("skill-active"), roundActive && SkillCatalog.IsActive(mine.Skill));
            if (SkillCatalog.IsPassive(mine.Skill))
            {
                SetText(L("passive-name"), SkillCatalog.DisplayName(mine.Skill));
                SetText(L("passive-desc"), SkillCatalog.Description(mine.Skill));
            }

            if (SkillCatalog.IsActive(mine.Skill))
            {
                SetText(L("active-name"), SkillCatalog.DisplayName(mine.Skill));
                SetText(L("active-type"), mine.ActiveSkillUsed ? "액티브 스킬 | 사용함" : "액티브 스킬 | 1회");
                SetClass(E("skill-active"), "kb-skill--used", mine.ActiveSkillUsed);
            }

            UpdateNameTags(snapshot, roundActive);
            UpdateCountdown(snapshot, remaining);
            UpdateResultPanel(snapshot);
            UpdateLotteryPanel(match, snapshot);
        }

        static string FormatTime(int seconds)
        {
            seconds = Mathf.Max(0, seconds);
            return $"{seconds / 60}:{seconds % 60:00}";
        }

        static void SetPips(VisualElement container, ref string key, int wins, int target)
        {
            int shown = Mathf.Clamp(target, 1, 10);
            string newKey = wins + "/" + shown;
            if (key == newKey)
            {
                return;
            }

            key = newKey;
            container.Clear();
            for (int i = 0; i < shown; i++)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.AddToClassList("kb-pip");
                pip.EnableInClassList("kb-pip--on", i < wins);
                container.Add(pip);
            }
        }

        void UpdateCountdown(MatchSnapshot snapshot, float remaining)
        {
            bool intro = snapshot.Phase == MatchPhase.RoundIntro;
            SetVisible(E("countdown"), intro);
            if (!intro)
            {
                m_LastCountdown = -1;
                return;
            }

            int number = Mathf.CeilToInt(Mathf.Max(0f, remaining));
            Label text = L("countdown-text");
            if (number != m_LastCountdown)
            {
                m_LastCountdown = number;
                SetText(text, number > 3 ? "준비!" : number > 0 ? number.ToString() : "시작!");

                // 숫자가 바뀔 때마다 크게 튀어나왔다가 제자리로(트랜지션)
                text.AddToClassList("kb-countdown-text--pop");
                text.schedule.Execute(() => text.RemoveFromClassList("kb-countdown-text--pop")).StartingIn(30);
            }

            SetText(L("countdown-sub"), snapshot.RoundNumber == 1 ? "재료가 쏟아집니다!" : $"{snapshot.RoundNumber} 라운드 시작!");
        }

        void UpdateNameTags(MatchSnapshot snapshot, bool visible)
        {
            VisualElement layer = E("nametags");
            Camera camera = m_Camera != null ? m_Camera.Camera : null;
            int used = 0;
            if (visible && camera != null && layer.panel != null)
            {
                foreach (PlayerAvatar avatar in PlayerAvatar.All)
                {
                    if (avatar == null || avatar == PlayerAvatar.Local || !snapshot.TryFindPlayer(avatar.OwnerClientId, out PlayerSlot slot))
                    {
                        continue;
                    }

                    Vector3 world = avatar.transform.position + Vector3.up * 2.0f;
                    Vector3 view = camera.WorldToViewportPoint(world);
                    if (view.z <= 0.1f || view.x < -0.1f || view.x > 1.1f || view.y < -0.1f || view.y > 1.1f)
                    {
                        continue;
                    }

                    Vector2 panelPosition = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, world, camera);
                    if (used >= m_NameTags.Count)
                    {
                        var tag = new Label { pickingMode = PickingMode.Ignore };
                        tag.AddToClassList("kb-nametag");
                        layer.Add(tag);
                        m_NameTags.Add(tag);
                    }

                    Label label = m_NameTags[used++];
                    SetText(label, slot.DisplayName);
                    Color seat = AvatarVisuals.SeatColor(slot.Seat);
                    label.style.borderLeftColor = seat;
                    label.style.borderRightColor = seat;
                    label.style.borderTopColor = seat;
                    label.style.borderBottomColor = seat;
                    label.style.left = panelPosition.x;
                    label.style.top = panelPosition.y;
                    label.style.translate = new Translate(Length.Percent(-50), Length.Percent(-100));
                    SetVisible(label, true);
                }
            }

            for (int i = used; i < m_NameTags.Count; i++)
            {
                SetVisible(m_NameTags[i], false);
            }
        }

        void UpdateResultPanel(MatchSnapshot snapshot)
        {
            // 정산 중에는 3D 연출(번호표가 장독대로 날아감)을 보여 주고, 표는 결과 단계에서 띄운다.
            bool show = snapshot.Phase == MatchPhase.RoundResult;
            SetVisible(E("result-panel"), show);
            if (!show)
            {
                return;
            }

            var players = new List<PlayerSlot>();
            for (int i = 0; i < MatchSnapshot.SlotCount; i++)
            {
                if (snapshot.TryGetSlot(i, out PlayerSlot slot))
                {
                    players.Add(slot);
                }
            }

            // 김치 많은 순, 같으면 라운드 승자 먼저, 그다음 좌석 순
            players.Sort((a, b) =>
            {
                int byKimchi = b.RoundKimchi.CompareTo(a.RoundKimchi);
                if (byKimchi != 0)
                {
                    return byKimchi;
                }

                bool aWin = a.ClientId == snapshot.RoundWinnerId;
                bool bWin = b.ClientId == snapshot.RoundWinnerId;
                return aWin != bWin ? (aWin ? -1 : 1) : a.Seat.CompareTo(b.Seat);
            });

            SetText(L("result-title"), "라운드 결과");
            SetText(L("result-sub"), snapshot.TryFindPlayer(snapshot.RoundWinnerId, out PlayerSlot winner)
                ? $"이번 라운드 승리: {winner.DisplayName}"
                : "이번 라운드는 승자가 없어요");

            for (int i = 0; i < MatchSnapshot.SlotCount; i++)
            {
                string p = "row" + i;
                bool has = i < players.Count;
                SetVisible(E(p), has);
                if (!has)
                {
                    continue;
                }

                PlayerSlot slot = players[i];
                bool isWinner = slot.ClientId == snapshot.RoundWinnerId;
                SetClass(E(p), "kb-result-row--winner", isWinner);
                Label rank = L(p + "-rank");
                SetText(rank, (i + 1).ToString());
                SetClass(rank, "kb-rank--1", isWinner);
                E(p + "-band").style.backgroundColor = AvatarVisuals.SeatColor(slot.Seat);
                SetText(L(p + "-name"), slot.DisplayName);
                SetText(L(p + "-char"), slot.Profile.DisplayName);
                SetText(L(p + "-kimchi"), slot.RoundKimchi.ToString());
                SetText(L(p + "-tickets"), slot.TicketCount.ToString());
                SetPips(E(p + "-wins"), ref m_RowPipsKey[i], slot.Wins, snapshot.TargetWins);
            }

            string footer = "번호표를 장독대에 넣는 중...";
            if (snapshot.Phase == MatchPhase.RoundResult)
            {
                footer = snapshot.TryFindPlayer(snapshot.LotteryWinnerId, out PlayerSlot lucky) && SkillCatalog.IsDefined(snapshot.LotterySkill)
                    ? $"다음 라운드 스킬: {lucky.DisplayName} - {SkillCatalog.DisplayName(snapshot.LotterySkill)}"
                    : "다음 라운드는 스킬 없이 진행합니다";
            }

            SetText(L("result-footer"), footer);
        }

        /// <summary>
        /// 정산/추첨 중계 화면. 가운데의 3D 연출(<see cref="LotteryStage"/>)을 가리지 않도록 위(제목)와 아래(자막, 당첨 카드)에만 띄운다.
        /// </summary>
        void UpdateLotteryPanel(MatchNetwork match, MatchSnapshot snapshot)
        {
            bool settlement = snapshot.Phase == MatchPhase.RoundSettlement;
            bool lottery = snapshot.Phase == MatchPhase.Lottery;
            SetVisible(E("lottery-panel"), settlement || lottery);
            if (!settlement && !lottery)
            {
                return;
            }

            Label caption = L("stage-caption");
            VisualElement reveal = E("lottery-reveal");
            if (settlement)
            {
                SetText(L("stage-title"), "정산! 김치 1개 = 번호표 1장");
                SetText(L("lottery-jar"), snapshot.TotalTickets > 0 ? $"번호표 {snapshot.TotalTickets}장이 장독대로 쏙쏙!" : "이번 라운드는 번호표가 없어요");
                SetText(caption, snapshot.TryFindPlayer(snapshot.RoundWinnerId, out PlayerSlot roundWinner)
                    ? $"라운드 승리: {roundWinner.DisplayName}!"
                    : "이번 라운드는 승자가 없어요");
                SetVisible(caption, true);
                caption.style.scale = new Scale(Vector2.one);
                SetClass(reveal, "kb-stage-reveal--hidden", true);
                return;
            }

            SetText(L("stage-title"), "김치전사의 추첨!");
            SetText(L("lottery-jar"), $"장독대 속 번호표 {snapshot.TotalTickets}장");
            bool revealed = LotteryStage.IsRevealed(snapshot, match.ServerNow);
            bool hasWinner = snapshot.WinningTicket > 0 && snapshot.TryFindPlayer(snapshot.LotteryWinnerId, out _);

            if (snapshot.TotalTickets == 0 || !revealed || !hasWinner)
            {
                SetVisible(caption, true);
                SetClass(reveal, "kb-stage-reveal--hidden", true);
                bool waiting = snapshot.TotalTickets > 0 && !revealed;
                SetText(caption, snapshot.TotalTickets == 0 ? "번호표가 없어 이번 추첨은 쉬어갑니다" : waiting ? "두근두근..." : "꽝! 다음 기회에");
                float pulse = waiting ? 1f + Mathf.Sin(Time.unscaledTime * 7f) * 0.05f : 1f;
                caption.style.scale = new Scale(new Vector2(pulse, pulse));
                return;
            }

            SetVisible(caption, false);
            SetClass(reveal, "kb-stage-reveal--hidden", false);
            SetText(L("ticket-number"), snapshot.WinningTicket.ToString());
            snapshot.TryFindPlayer(snapshot.LotteryWinnerId, out PlayerSlot lucky);
            bool isMe = lucky.ClientId == match.NetworkManager.LocalClientId;
            SetText(L("lottery-winner"), isMe ? "내가 당첨됐어요!" : $"{lucky.DisplayName} 님 당첨!");
            bool passive = SkillCatalog.IsPassive(snapshot.LotterySkill);
            SetText(L("reward-type"), passive ? "다음 라운드 패시브 스킬" : "다음 라운드 액티브 스킬 (1회)");
            SetText(L("reward-icon-text"), passive ? "P" : "1회");
            E("reward-icon").style.backgroundColor = passive ? new Color(0.56f, 0.82f, 0.31f) : new Color(0.91f, 0.21f, 0.17f);
            SetText(L("reward-name"), SkillCatalog.DisplayName(snapshot.LotterySkill));
            SetText(L("reward-desc"), SkillCatalog.Description(snapshot.LotterySkill));
        }

        void HandleLocalHit(PlayerAvatar avatar, Vector3 point, IKimchiHittable target)
        {
            m_HitUntil = Time.unscaledTime + 0.08f;
        }

        // ------------------------------------------------------------------ 피날레

        void UpdateFinale(MatchNetwork match, MatchSnapshot snapshot, float deltaTime)
        {
            SetFinaleActive(true);
            bool found = snapshot.TryFindPlayer(snapshot.MatchWinnerId, out PlayerSlot winner);
            SetText(L("finale-name"), found ? winner.DisplayName : "?");
            SetText(L("finale-char"), found ? winner.Profile.DisplayName : string.Empty);

            bool isHost = match.IsLocalHost;
            bool ready = match.ServerNow - snapshot.PhaseStartTime >= new MatchTimings().FinaleMinSeconds;
            Button toLobby = Q<Button>("btn-finale-lobby");
            SetVisible(toLobby, isHost);
            toLobby.SetEnabled(ready);
            SetText(Q<Button>("btn-finale-leave"), isHost ? "방 닫기" : "방 나가기");
            SetVisible(L("finale-wait"), !isHost);
            UpdateConfetti(deltaTime);
        }

        /// <summary>김치 폭죽: 색종이를 떨어뜨린다(피날레 동안만).</summary>
        void SetFinaleActive(bool active)
        {
            if (active == m_FinaleActive)
            {
                return;
            }

            m_FinaleActive = active;
            VisualElement layer = E("confetti");
            layer.Clear();
            m_Confetti.Clear();
            if (!active)
            {
                return;
            }

            Color[] colors =
            {
                new Color(0.91f, 0.21f, 0.17f), new Color(0.56f, 0.82f, 0.31f), new Color(1f, 0.79f, 0.24f),
                new Color(1f, 0.36f, 0.58f), Color.white,
            };
            for (int i = 0; i < 80; i++)
            {
                var piece = new VisualElement { pickingMode = PickingMode.Ignore };
                piece.AddToClassList("kb-confetto");
                piece.style.backgroundColor = colors[i % colors.Length];
                layer.Add(piece);
                m_Confetti.Add(new ConfettiPiece
                {
                    Element = piece,
                    Position = new Vector2(UnityEngine.Random.Range(0f, 1920f), UnityEngine.Random.Range(-1100f, -20f)),
                    Velocity = new Vector2(UnityEngine.Random.Range(-60f, 60f), UnityEngine.Random.Range(180f, 360f)),
                    Spin = UnityEngine.Random.Range(-360f, 360f),
                });
            }
        }

        void UpdateConfetti(float deltaTime)
        {
            float time = Time.unscaledTime;
            for (int i = 0; i < m_Confetti.Count; i++)
            {
                ConfettiPiece piece = m_Confetti[i];
                piece.Position += piece.Velocity * deltaTime;
                piece.Position.x += Mathf.Sin(time * 2f + i) * 30f * deltaTime;
                if (piece.Position.y > 1100f)
                {
                    piece.Position = new Vector2(UnityEngine.Random.Range(0f, 1920f), -30f);
                }

                piece.Element.style.left = piece.Position.x;
                piece.Element.style.top = piece.Position.y;
                piece.Element.style.rotate = new Rotate(new Angle(time * piece.Spin + i * 37f, AngleUnit.Degree));
                m_Confetti[i] = piece;
            }
        }

        // ------------------------------------------------------------------ 마우스/메뉴 상태

        static bool IsInMatchPhase(out MatchPhase phase)
        {
            MatchNetwork match = MatchNetwork.Instance;
            phase = match != null && match.IsSpawned ? match.Snapshot.Phase : MatchPhase.Lobby;
            return match != null && match.IsSpawned && phase != MatchPhase.Lobby && phase != MatchPhase.Finale;
        }

        void UpdateMenuToggle()
        {
            Keyboard keyboard = Keyboard.current;
            bool inRoom = m_Session != null && m_Session.Status == SessionStatus.InRoom;
            if (!inRoom)
            {
                LocalControl.MenuOpen = false;
                return;
            }

            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                if (m_CsOpen)
                {
                    CloseCharacterSelect(); // 캐릭터 선택 화면에서는 Esc 가 "돌아가기"
                    return;
                }

                LocalControl.MenuOpen = !LocalControl.MenuOpen;
            }
        }

        static void UpdateCursor()
        {
            bool wantLock = IsInMatchPhase(out MatchPhase phase) &&
                            (phase == MatchPhase.RoundIntro || phase == MatchPhase.RoundPlaying) &&
                            !LocalControl.MenuOpen && Application.isFocused;
            CursorLockMode mode = wantLock ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != mode)
            {
                Cursor.lockState = mode;
                Cursor.visible = !wantLock;
            }
        }
    }
}
