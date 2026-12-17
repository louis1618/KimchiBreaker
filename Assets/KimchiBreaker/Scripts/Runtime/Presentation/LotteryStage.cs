using System.Collections.Generic;
using KimchiBreaker.Core;
using KimchiBreaker.Net;
using UnityEngine;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 라운드가 끝난 뒤의 무대 연출: 정산 → 김치전사 추첨 → 결과.
    ///
    /// 정산(RoundSettlement)
    ///   김장매트 한가운데서 투명 장독대(남현 님 SkillJar 모델)가 솟아오르고,
    ///   각 플레이어 자리에서 번호표(김치 1개 = 1장, 좌석 색)가 포물선을 그리며 장독대 안으로 쏙쏙 들어간다.
    /// 추첨(Lottery)
    ///   조명이 어두워지고 하늘에서 김치전사가 쿵! 떨어진다(먼지, 화면 흔들림) → 장독대를 휘휘 섞는다(번호표가 안에서 소용돌이)
    ///   → <see cref="RevealFraction"/> 시점에 황금 번호표를 번쩍 뽑아 올리고, 당첨자 색 꽃가루가 쏟아진다. 당첨자 자리에 조명.
    /// 결과(RoundResult)
    ///   황금 번호표가 당첨자에게 날아가고, 김치전사는 하늘로 점프해 퇴장, 장독대는 다시 바닥으로 들어간다.
    ///
    /// 모든 움직임은 "단계 시작 후 지난 시간"과 이미 동기화된 스냅숏(번호표 수, 당첨자)만으로 계산하므로
    /// 추가 네트워크 통신 없이 모든 PC 가 같은 장면을 본다. 중간에 들어와도 그 시점의 장면부터 이어진다.
    /// 김치전사는 각 PC 에서 내 자리를 바라보도록 선다(모두가 정면을 본다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LotteryStage : MonoBehaviour
    {
        /// <summary>추첨 시간 중 이 비율이 지나면 당첨을 발표한다(화면/캐릭터/무대가 모두 이 값을 쓴다).</summary>
        public const float RevealFraction = 0.55f;

        const float k_JarHeight = 1.3f;
        const float k_JarSink = 1.9f;
        const float k_JarRiseSeconds = 0.9f;
        const float k_TicketFirstLaunch = 0.8f;
        const float k_TicketFlight = 0.85f;
        const int k_MaxTicketsPerPlayer = 10;
        const int k_TicketPool = k_MaxTicketsPerPlayer * GameRules.MaxPlayers;
        const float k_DropStart = 0.35f;
        const float k_DropSeconds = 0.75f;
        const float k_DropHeight = 11f;
        const float k_PoseUntil = 1.9f;
        const int k_ConfettiCount = 72;
        const int k_DustCount = 12;
        const int k_SparkCount = 18;
        const float k_SunDim = 0.35f;

        static readonly Color s_Kimchi = new Color(0.82f, 0.14f, 0.09f);
        static readonly Color s_Gold = new Color(1f, 0.79f, 0.24f);
        static readonly Color s_Dust = new Color(0.78f, 0.7f, 0.62f);
        static readonly Color[] s_ConfettiExtra = { new Color(1f, 0.79f, 0.24f), Color.white, new Color(0.56f, 0.82f, 0.31f), new Color(1f, 0.36f, 0.58f) };

        // ------------------------------------------------------------------ 카메라에 알려 주는 값

        /// <summary>지금 무대 연출 중인지(정산/추첨). 카메라가 무대를 비춘다.</summary>
        public static bool Showing { get; private set; }

        /// <summary>카메라가 바라볼 지점.</summary>
        public static Vector3 Focus { get; private set; } = new Vector3(0f, 1f, 0f);

        /// <summary>카메라가 다가갈 정도(0~1).</summary>
        public static float Zoom { get; private set; }

        /// <summary>화면 흔들림 세기(0~1).</summary>
        public static float Shake { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Showing = false;
            Focus = new Vector3(0f, 1f, 0f);
            Zoom = 0f;
            Shake = 0f;
        }

        /// <summary>추첨 결과를 공개할 시점이 지났는지. 추첨 단계가 아니면 false.</summary>
        public static bool IsRevealed(MatchSnapshot snapshot, double now)
        {
            if (snapshot.Phase != MatchPhase.Lottery)
            {
                return false;
            }

            double duration = snapshot.HasDeadline ? snapshot.PhaseEndTime - snapshot.PhaseStartTime : 0.0;
            return duration <= 0.0 || now - snapshot.PhaseStartTime >= duration * RevealFraction;
        }

        // ------------------------------------------------------------------ 무대 구성

        struct TicketFlight
        {
            public int Seat;
            public float Launch;
            public Vector3 From;
            public Vector3 Jitter;
            public float Spin;
        }

        Transform m_JarRoot;
        Transform m_JarTilt;
        Renderer m_Fill;
        float m_JarTop = k_JarHeight;
        readonly Transform[] m_Tickets = new Transform[k_TicketPool];
        readonly Renderer[] m_TicketRenderers = new Renderer[k_TicketPool];
        readonly List<TicketFlight> m_Flights = new List<TicketFlight>();
        double m_FlightsKey = double.NaN;
        int m_FlightsRound = -1;

        Transform m_WarriorRoot;
        CharacterRig m_Warrior;
        bool m_WarriorTried;
        Renderer m_WarriorFallback;

        Transform m_Golden;
        Renderer m_GoldenStripe;
        readonly Transform[] m_Confetti = new Transform[k_ConfettiCount];
        readonly Renderer[] m_ConfettiRenderers = new Renderer[k_ConfettiCount];
        readonly Transform[] m_Dust = new Transform[k_DustCount];
        readonly Transform[] m_Sparks = new Transform[k_SparkCount];

        Light m_JarSpot;
        Light m_WinnerSpot;
        float m_SunBase = -1f;
        Camera m_Camera;

        MatchPhase m_LastPhase = MatchPhase.Lobby;
        double m_LastPhaseStart = double.NaN;
        float m_LotteryLength = 9f;
        Color m_WinnerColor = Color.white;
        int m_WinnerSeat = -1;

        public static LotteryStage Create()
        {
            var go = new GameObject("LotteryStage");
            return go.AddComponent<LotteryStage>();
        }

        void Awake()
        {
            BuildJar();
            BuildTickets();
            BuildGoldenTicket();
            BuildParticles();
            BuildLights();

            m_WarriorRoot = new GameObject("Warrior").transform;
            m_WarriorRoot.SetParent(transform, false);
            HideAll();
        }

        void BuildJar()
        {
            m_JarRoot = new GameObject("Jar").transform;
            m_JarRoot.SetParent(transform, false);
            m_JarTilt = new GameObject("Tilt").transform;
            m_JarTilt.SetParent(m_JarRoot, false);

            ArtCatalog catalog = ArtCatalog.Instance;
            GameObject visual = null;
            if (catalog != null && catalog.SkillJar != null)
            {
                visual = ArtVisuals.CloneVisual(catalog.SkillJar, m_JarTilt, "JarVisual", catalog.SkillJarMaterials);
                if (visual != null)
                {
                    ArtVisuals.FitUniform(visual, k_JarHeight, bottomAtOrigin: true);
                    if (ArtVisuals.TryGetLocalBounds(m_JarTilt, visual, out Bounds bounds))
                    {
                        m_JarTop = bounds.max.y;
                    }
                }
            }

            if (visual == null)
            {
                // 모델이 없으면 반투명 느낌의 둥근 항아리 도형으로 대신한다.
                RuntimeVisuals.CreatePart(PrimitiveType.Sphere, m_JarTilt, "JarBody", new Vector3(0f, k_JarHeight * 0.45f, 0f),
                    new Vector3(1.05f, k_JarHeight * 0.9f, 1.05f), new Color(0.85f, 0.93f, 0.95f));
                RuntimeVisuals.CreatePart(PrimitiveType.Cylinder, m_JarTilt, "JarNeck", new Vector3(0f, k_JarHeight * 0.92f, 0f),
                    new Vector3(0.6f, 0.08f, 0.6f), new Color(0.75f, 0.85f, 0.88f));
                m_JarTop = k_JarHeight;
            }

            // 장독대 안에 쌓이는 김치(번호표가 들어갈수록 차오른다). 유리 너머로 보인다.
            m_Fill = RuntimeVisuals.CreatePart(PrimitiveType.Cylinder, m_JarTilt, "Fill", Vector3.zero, Vector3.one, s_Kimchi);
        }

        void BuildTickets()
        {
            for (int i = 0; i < k_TicketPool; i++)
            {
                m_TicketRenderers[i] = RuntimeVisuals.CreatePart(PrimitiveType.Cube, transform, "Ticket" + i, Vector3.zero, new Vector3(0.22f, 0.025f, 0.13f), Color.white);
                m_Tickets[i] = m_TicketRenderers[i].transform;
            }
        }

        void BuildGoldenTicket()
        {
            m_Golden = new GameObject("GoldenTicket").transform;
            m_Golden.SetParent(transform, false);
            RuntimeVisuals.CreatePart(PrimitiveType.Cube, m_Golden, "Body", Vector3.zero, new Vector3(0.9f, 0.5f, 0.05f), s_Gold);
            RuntimeVisuals.CreatePart(PrimitiveType.Cube, m_Golden, "Border", new Vector3(0f, 0f, 0.012f), new Vector3(0.98f, 0.58f, 0.04f), new Color(0.36f, 0.22f, 0.13f));
            m_GoldenStripe = RuntimeVisuals.CreatePart(PrimitiveType.Cube, m_Golden, "Stripe", new Vector3(0f, 0.13f, -0.03f), new Vector3(0.9f, 0.12f, 0.02f), Color.white);
            // 가운데 김치(빨간 원) 무늬
            RuntimeVisuals.CreatePart(PrimitiveType.Cylinder, m_Golden, "Mark", new Vector3(0f, -0.06f, -0.03f), new Vector3(0.2f, 0.01f, 0.2f), s_Kimchi)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        void BuildParticles()
        {
            var random = new System.Random(1234);
            for (int i = 0; i < k_ConfettiCount; i++)
            {
                m_ConfettiRenderers[i] = RuntimeVisuals.CreatePart(PrimitiveType.Cube, transform, "Confetti" + i, Vector3.zero,
                    new Vector3(0.07f + (float)random.NextDouble() * 0.04f, 0.008f, 0.12f), Color.white);
                m_ConfettiRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_Confetti[i] = m_ConfettiRenderers[i].transform;
            }

            for (int i = 0; i < k_DustCount; i++)
            {
                Renderer dust = RuntimeVisuals.CreatePart(PrimitiveType.Sphere, transform, "Dust" + i, Vector3.zero, Vector3.one, s_Dust);
                dust.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_Dust[i] = dust.transform;
            }

            for (int i = 0; i < k_SparkCount; i++)
            {
                Renderer spark = RuntimeVisuals.CreatePart(PrimitiveType.Cube, transform, "Spark" + i, Vector3.zero, Vector3.one * 0.09f, s_Gold);
                spark.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_Sparks[i] = spark.transform;
            }
        }

        void BuildLights()
        {
            m_JarSpot = CreateSpot("JarSpot", new Color(1f, 0.92f, 0.78f), 42f);
            m_WinnerSpot = CreateSpot("WinnerSpot", new Color(1f, 0.85f, 0.55f), 36f);
        }

        Light CreateSpot(string name, Color color, float angle)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = color;
            light.spotAngle = angle;
            light.innerSpotAngle = angle * 0.6f;
            light.range = 16f;
            light.intensity = 0f;
            light.shadows = LightShadows.Soft;
            light.enabled = false;
            return light;
        }

        // ------------------------------------------------------------------ 매 프레임

        void Update()
        {
            MatchNetwork match = MatchNetwork.Instance;
            if (match == null || !match.IsSpawned)
            {
                HideAll();
                m_LastPhase = MatchPhase.Lobby;
                return;
            }

            MatchSnapshot snapshot = match.Snapshot;
            float elapsed = Mathf.Max(0f, (float)(match.ServerNow - snapshot.PhaseStartTime));
            float duration = snapshot.HasDeadline ? (float)(snapshot.PhaseEndTime - snapshot.PhaseStartTime) : 0f;
            if (snapshot.Phase != m_LastPhase || snapshot.PhaseStartTime != m_LastPhaseStart)
            {
                OnPhaseEntered(snapshot, duration);
            }

            m_Camera = Camera.main;
            Shake = 0f;
            Zoom = 0f;
            Focus = new Vector3(0f, 1f, 0f);

            switch (snapshot.Phase)
            {
                case MatchPhase.RoundSettlement:
                    Showing = true;
                    UpdateSettlement(snapshot, elapsed, duration);
                    break;
                case MatchPhase.Lottery:
                    Showing = true;
                    UpdateLottery(snapshot, elapsed, duration);
                    break;
                case MatchPhase.RoundResult:
                    Showing = false;
                    UpdateResult(snapshot, elapsed);
                    break;
                default:
                    HideAll();
                    break;
            }

            if (m_Warrior != null && m_WarriorRoot.gameObject.activeSelf)
            {
                m_Warrior.Tick(Time.deltaTime);
            }
        }

        void LateUpdate()
        {
            if (m_Warrior != null && m_WarriorRoot.gameObject.activeSelf)
            {
                m_Warrior.ApplyLook();
            }
        }

        void OnPhaseEntered(MatchSnapshot snapshot, float duration)
        {
            if (snapshot.Phase == MatchPhase.Lottery && duration > 0f)
            {
                m_LotteryLength = duration;
            }

            m_LastPhase = snapshot.Phase;
            m_LastPhaseStart = snapshot.PhaseStartTime;

            m_WinnerSeat = -1;
            if (snapshot.TryFindPlayer(snapshot.LotteryWinnerId, out PlayerSlot winner))
            {
                m_WinnerSeat = winner.Seat;
                m_WinnerColor = AvatarVisuals.SeatColor(winner.Seat);
            }

            // 색은 단계가 바뀔 때 한 번만 칠한다(매 프레임 칠하면 쓰레기 메모리가 생긴다).
            RuntimeVisuals.SetColor(m_GoldenStripe, m_WinnerColor);
            for (int i = 0; i < m_ConfettiRenderers.Length; i++)
            {
                RuntimeVisuals.SetColor(m_ConfettiRenderers[i], i % 3 == 0 ? m_WinnerColor : s_ConfettiExtra[i % s_ConfettiExtra.Length]);
            }
        }

        // ------------------------------------------------------------------ 정산

        void UpdateSettlement(MatchSnapshot snapshot, float t, float duration)
        {
            RebuildFlights(snapshot, duration);
            SetWarriorVisible(false);
            SetGoldenVisible(false);
            HideConfetti();
            HideSparks();
            SetLights(0f, 0f);

            // 장독대가 매트 아래에서 통통 튀며 솟아오른다
            float rise = EaseOutBack(Mathf.Clamp01(t / k_JarRiseSeconds));
            float wobble = 0f;
            int landed = 0;
            for (int i = 0; i < m_Tickets.Length; i++)
            {
                if (i >= m_Flights.Count)
                {
                    m_TicketRenderers[i].enabled = false;
                    continue;
                }

                TicketFlight flight = m_Flights[i];
                float u = (t - flight.Launch) / k_TicketFlight;
                if (u < 0f)
                {
                    m_TicketRenderers[i].enabled = false;
                    continue;
                }

                if (u >= 1f)
                {
                    m_TicketRenderers[i].enabled = false;
                    landed++;
                    float since = (u - 1f) * k_TicketFlight;
                    wobble += Mathf.Exp(-since * 6f) * Mathf.Sin(since * 26f) * 2.2f;
                    continue;
                }

                // 자리에서 장독대 입구까지 포물선
                Vector3 to = JarMouth() + flight.Jitter;
                Vector3 position = Vector3.Lerp(flight.From, to, u);
                position.y += Mathf.Sin(u * Mathf.PI) * 1.5f;
                m_Tickets[i].SetPositionAndRotation(position, Quaternion.Euler(u * flight.Spin, u * flight.Spin * 0.7f, u * 200f));
                m_TicketRenderers[i].enabled = true;
            }

            float fill = m_Flights.Count > 0 ? (float)landed / m_Flights.Count : 0f;
            PlaceJar(Mathf.Lerp(-k_JarSink, 0f, rise), wobble, 0f, t * 8f, fill);
            Focus = new Vector3(0f, 1.1f, 0f);
            Zoom = 0f;
        }

        /// <summary>좌석별 번호표 비행 일정(같은 정산 단계에서는 한 번만 만든다).</summary>
        void RebuildFlights(MatchSnapshot snapshot, float duration)
        {
            if (m_FlightsKey == snapshot.PhaseStartTime && m_FlightsRound == snapshot.RoundNumber)
            {
                return;
            }

            m_FlightsKey = snapshot.PhaseStartTime;
            m_FlightsRound = snapshot.RoundNumber;
            m_Flights.Clear();

            var counts = new int[GameRules.MaxPlayers];
            int rounds = 0;
            for (int i = 0; i < MatchSnapshot.SlotCount; i++)
            {
                if (snapshot.TryGetSlot(i, out PlayerSlot slot) && slot.Seat >= 0 && slot.Seat < counts.Length)
                {
                    counts[slot.Seat] = Mathf.Min(slot.TicketCount, k_MaxTicketsPerPlayer);
                    rounds = Mathf.Max(rounds, counts[slot.Seat]);
                }
            }

            // 모든 자리에서 동시에 한 장씩 번갈아 던진다. 마지막 장이 단계가 끝나기 전에 들어가도록 간격을 맞춘다.
            int total = 0;
            for (int seat = 0; seat < counts.Length; seat++)
            {
                total += counts[seat];
            }

            float window = Mathf.Max(0.5f, (duration > 0f ? duration : 5f) - k_TicketFirstLaunch - k_TicketFlight - 0.5f);
            float stagger = total > 1 ? Mathf.Min(0.22f, window / (total - 1)) : 0f;
            var random = new System.Random(snapshot.RoundNumber * 7919 + 17);
            int index = 0;
            for (int r = 0; r < rounds; r++)
            {
                for (int seat = 0; seat < counts.Length; seat++)
                {
                    if (counts[seat] <= r)
                    {
                        continue;
                    }

                    Vector3 seatPosition = GameArena.SeatPosition(seat);
                    Vector3 inward = -seatPosition.normalized;
                    m_Flights.Add(new TicketFlight
                    {
                        Seat = seat,
                        Launch = k_TicketFirstLaunch + index * stagger,
                        From = seatPosition + inward * 0.6f + Vector3.up * 1.25f,
                        Jitter = new Vector3((float)random.NextDouble() * 0.24f - 0.12f, 0f, (float)random.NextDouble() * 0.24f - 0.12f),
                        Spin = 360f + (float)random.NextDouble() * 540f,
                    });
                    m_TicketRenderers[m_Flights.Count - 1].enabled = false;
                    RuntimeVisuals.SetColor(m_TicketRenderers[m_Flights.Count - 1], AvatarVisuals.SeatColor(seat));
                    index++;
                }
            }
        }

        // ------------------------------------------------------------------ 추첨

        void UpdateLottery(MatchSnapshot snapshot, float t, float duration)
        {
            if (duration <= 0f)
            {
                duration = m_LotteryLength;
            }

            RebuildFlights(snapshot, duration);
            float reveal = duration * RevealFraction;
            bool hasWinner = snapshot.WinningTicket > 0 && m_WinnerSeat >= 0;
            int tickets = m_Flights.Count;

            // 조명: 경기장은 어둡게, 장독대에는 스포트라이트
            float dim = Mathf.Clamp01(t / 0.6f);
            SetLights(dim, t >= reveal && hasWinner ? Mathf.Clamp01((t - reveal) / 0.4f) : 0f);

            // 김치전사: 하늘에서 쿵!
            Vector3 toLocal = LocalSeatDirection();
            Vector3 standAt = -toLocal * 1.05f;
            float landAt = k_DropStart + k_DropSeconds;
            CharacterRig warrior = EnsureWarrior();
            SetWarriorVisible(t >= k_DropStart);
            float height = 0f;
            float squash = 0f;
            if (t < landAt)
            {
                float u = Mathf.Clamp01((t - k_DropStart) / k_DropSeconds);
                height = k_DropHeight * (1f - u * u); // 점점 빨라지며 떨어진다
                squash = -0.12f; // 떨어지는 동안은 살짝 길쭉하게
            }
            else
            {
                float since = t - landAt;
                squash = since < 0.45f ? Mathf.Sin(since / 0.45f * Mathf.PI * 2f) * (1f - since / 0.45f) * 0.28f : 0f;
                Shake = Mathf.Max(Shake, Mathf.Clamp01(1f - since / 0.55f));
                UpdateDust(standAt, since);
            }

            if (t < landAt)
            {
                HideDust();
            }

            m_WarriorRoot.SetPositionAndRotation(standAt + Vector3.up * (0.05f + height), Quaternion.LookRotation(toLocal));
            m_WarriorRoot.localScale = new Vector3(1f + squash * 0.5f, 1f - squash, 1f + squash * 0.5f);

            if (warrior != null)
            {
                if (t < landAt)
                {
                    warrior.SetBase(CharacterAnim.Surprised);
                    warrior.SetBaseExpression(Expression.Surprised);
                }
                else if (t < k_PoseUntil)
                {
                    warrior.SetBase(CharacterAnim.Cheer); // 착지 포즈
                    warrior.SetBaseExpression(Expression.Excited);
                }
                else if (t < reveal)
                {
                    warrior.SetBase(tickets > 0 ? CharacterAnim.Mix : CharacterAnim.Idle);
                    warrior.SetBaseExpression(Expression.Focus);
                }
                else
                {
                    warrior.SetBase(hasWinner ? CharacterAnim.Cheer : CharacterAnim.Surprised);
                    warrior.SetBaseExpression(hasWinner ? Expression.Laugh : Expression.Surprised);
                }
            }

            // 장독대: 섞는 동안 점점 세게 흔들리고, 번호표가 안에서 소용돌이친다.
            float mix = Mathf.Clamp01((t - k_PoseUntil) / Mathf.Max(0.1f, reveal - k_PoseUntil));
            bool mixing = t >= k_PoseUntil && t < reveal && tickets > 0;
            float wobble = mixing ? Mathf.Sin(t * 17f) * Mathf.Lerp(2f, 8f, mix) : 0f;
            float wobbleZ = mixing ? Mathf.Cos(t * 13f) * Mathf.Lerp(1.5f, 6f, mix) : 0f;
            if (t >= reveal && t < reveal + 0.5f)
            {
                float since = t - reveal;
                wobble = Mathf.Sin(since * 30f) * (1f - since / 0.5f) * 6f; // 뽑는 순간 출렁
            }

            PlaceJar(0f, wobble, wobbleZ, t * (mixing ? 40f : 8f), tickets > 0 ? 1f : 0f);
            if (mixing)
            {
                Shake = Mathf.Max(Shake, mix * 0.18f);
            }

            UpdateSwirl(t, mixing, tickets);

            // 뽑기!
            Vector3 golden = JarMouth() + Vector3.up * 1.7f;
            if (t >= reveal && hasWinner)
            {
                float since = t - reveal;
                float pop = EaseOutBack(Mathf.Clamp01(since / 0.6f));
                Vector3 from = JarMouth();
                Vector3 position = Vector3.LerpUnclamped(from, golden, pop) + Vector3.up * Mathf.Sin(since * 2.4f) * 0.06f;
                float spin = Mathf.Max(0f, 1f - since / 0.7f) * 720f;
                SetGoldenVisible(true);
                m_Golden.SetPositionAndRotation(position, FaceCamera(position) * Quaternion.Euler(0f, spin, 0f));
                m_Golden.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(since / 0.35f));
                UpdateSparks(position, since);
                UpdateConfetti(t - reveal);
                if (since < 0.5f)
                {
                    Shake = Mathf.Max(Shake, 0.45f * (1f - since / 0.5f));
                }

                Focus = Vector3.Lerp(new Vector3(0f, 1.2f, 0f), golden, Mathf.Clamp01(since / 0.6f));
                Zoom = Mathf.Lerp(0.15f, 0.3f, Mathf.Clamp01(since / 0.8f));
            }
            else
            {
                SetGoldenVisible(false);
                HideSparks();
                HideConfetti();
                // 착지 순간에는 김치전사를, 섞는 동안에는 장독대를 본다
                float onWarrior = t < landAt ? Mathf.Clamp01((t - k_DropStart) / k_DropSeconds) : Mathf.Clamp01(1f - (t - k_PoseUntil) / 0.8f);
                Focus = Vector3.Lerp(new Vector3(0f, 1.1f, 0f), standAt + Vector3.up * 1.3f, onWarrior * 0.6f);
                Zoom = mixing ? mix * 0.15f : 0.05f;
            }

            // 당첨자 자리를 비추는 조명
            if (hasWinner && m_WinnerSeat >= 0)
            {
                Vector3 seat = GameArena.SeatPosition(m_WinnerSeat);
                m_WinnerSpot.transform.SetPositionAndRotation(seat + Vector3.up * 6.5f - seat.normalized * 1.2f,
                    Quaternion.LookRotation((seat + Vector3.up * 0.8f) - (seat + Vector3.up * 6.5f - seat.normalized * 1.2f)));
            }
        }

        void UpdateSwirl(float t, bool mixing, int tickets)
        {
            for (int i = 0; i < m_Tickets.Length; i++)
            {
                if (!mixing || i >= tickets)
                {
                    m_TicketRenderers[i].enabled = false;
                    continue;
                }

                // 장독대 안(유리 너머)에서 소용돌이
                float phase = i * 2.39996f; // 황금각: 고르게 퍼진다
                float angle = phase + t * (5f + (i % 3));
                float radius = 0.18f + (i % 4) * 0.05f;
                float height = 0.25f + Mathf.Repeat(i * 0.137f + t * 0.35f, 1f) * (m_JarTop * 0.55f);
                Vector3 local = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
                m_Tickets[i].SetPositionAndRotation(m_JarTilt.TransformPoint(local), Quaternion.Euler(t * 300f + i * 40f, t * 200f, i * 25f));
                m_TicketRenderers[i].enabled = true;
            }
        }

        // ------------------------------------------------------------------ 결과

        void UpdateResult(MatchSnapshot snapshot, float t)
        {
            HideDust();
            HideSparks();
            for (int i = 0; i < m_Tickets.Length; i++)
            {
                m_TicketRenderers[i].enabled = false;
            }

            // 조명은 1초에 걸쳐 원래대로
            float back = 1f - Mathf.Clamp01(t / 1f);
            SetLights(back, back);

            // 황금 번호표가 당첨자에게 날아가 쏙 사라진다
            if (m_WinnerSeat >= 0 && t < 0.9f && snapshot.WinningTicket > 0)
            {
                float u = Mathf.Clamp01(t / 0.9f);
                Vector3 from = JarMouth() + Vector3.up * 1.7f;
                Vector3 to = GameArena.SeatPosition(m_WinnerSeat) + Vector3.up * 1.4f;
                Vector3 position = Vector3.Lerp(from, to, u * u);
                position.y += Mathf.Sin(u * Mathf.PI) * 0.8f;
                SetGoldenVisible(true);
                m_Golden.SetPositionAndRotation(position, FaceCamera(position) * Quaternion.Euler(0f, u * 540f, 0f));
                m_Golden.localScale = Vector3.one * Mathf.Lerp(1f, 0.15f, u);
            }
            else
            {
                SetGoldenVisible(false);
            }

            // 꽃가루는 마저 떨어지고 끝난다(추첨을 본 경우에만)
            if (m_LotteryLength > 0f && m_WinnerSeat >= 0)
            {
                UpdateConfetti(m_LotteryLength * (1f - RevealFraction) + t);
            }
            else
            {
                HideConfetti();
            }

            // 김치전사: 살짝 웅크렸다가 하늘로 점프해 퇴장
            CharacterRig warrior = EnsureWarrior();
            Vector3 toLocal = LocalSeatDirection();
            Vector3 standAt = -toLocal * 1.05f;
            float height = 0f;
            float squash = 0f;
            if (t < 0.45f)
            {
                squash = Mathf.Sin(Mathf.Clamp01(t / 0.45f) * Mathf.PI) * 0.22f; // 웅크림
            }
            else
            {
                float u = (t - 0.45f) / 0.9f;
                height = k_DropHeight * u * u;
                squash = -0.15f;
            }

            bool warriorVisible = height < k_DropHeight;
            SetWarriorVisible(warriorVisible);
            if (warriorVisible)
            {
                m_WarriorRoot.SetPositionAndRotation(standAt + Vector3.up * (0.05f + height), Quaternion.LookRotation(toLocal));
                m_WarriorRoot.localScale = new Vector3(1f + squash * 0.5f, 1f - squash, 1f + squash * 0.5f);
                if (warrior != null)
                {
                    warrior.SetBase(CharacterAnim.Cheer);
                    warrior.SetBaseExpression(Expression.Excited);
                }
            }

            // 장독대는 다시 매트 아래로
            float sink = Mathf.Clamp01((t - 1.1f) / 0.9f);
            sink *= sink;
            if (sink >= 1f)
            {
                SetJarVisible(false);
            }
            else
            {
                PlaceJar(-k_JarSink * sink, 0f, 0f, t * 8f, m_Flights.Count > 0 ? 1f - sink : 0f);
            }
        }

        // ------------------------------------------------------------------ 부품

        void PlaceJar(float y, float tiltX, float tiltZ, float spin, float fill)
        {
            SetJarVisible(true);
            m_JarRoot.localPosition = new Vector3(0f, y, 0f);
            m_JarTilt.localRotation = Quaternion.Euler(tiltX, spin, tiltZ);
            fill = Mathf.Clamp01(fill);
            m_Fill.enabled = fill > 0.01f;
            float level = m_JarTop * 0.5f * fill;
            m_Fill.transform.localPosition = new Vector3(0f, 0.08f + level * 0.5f, 0f);
            m_Fill.transform.localScale = new Vector3(0.62f, Mathf.Max(0.001f, level * 0.5f), 0.62f);
        }

        Vector3 JarMouth() => m_JarRoot.position + Vector3.up * (m_JarTop + 0.05f);

        void SetJarVisible(bool visible)
        {
            if (m_JarRoot.gameObject.activeSelf != visible)
            {
                m_JarRoot.gameObject.SetActive(visible);
            }
        }

        CharacterRig EnsureWarrior()
        {
            if (m_Warrior != null || m_WarriorTried)
            {
                return m_Warrior;
            }

            m_WarriorTried = true;
            m_Warrior = CharacterRig.TryCreate(CharacterCatalog.Warrior, m_WarriorRoot, CharacterCatalog.Warrior.Height);
            if (m_Warrior == null)
            {
                // 모델이 없으면 빨간 캡슐로라도 등장한다
                m_WarriorFallback = RuntimeVisuals.CreatePart(PrimitiveType.Capsule, m_WarriorRoot, "WarriorFallback", new Vector3(0f, 0.8f, 0f),
                    new Vector3(0.75f, 0.8f, 0.75f), new Color(0.75f, 0.22f, 0.17f));
            }

            return m_Warrior;
        }

        void SetWarriorVisible(bool visible)
        {
            if (m_WarriorRoot.gameObject.activeSelf != visible)
            {
                m_WarriorRoot.gameObject.SetActive(visible);
            }
        }

        void SetGoldenVisible(bool visible)
        {
            if (m_Golden.gameObject.activeSelf != visible)
            {
                m_Golden.gameObject.SetActive(visible);
            }
        }

        /// <summary>경기장 중앙에서 내 자리 쪽으로 향하는 수평 방향.</summary>
        static Vector3 LocalSeatDirection()
        {
            PlayerAvatar local = PlayerAvatar.Local;
            Vector3 seat = GameArena.SeatPosition(local != null ? local.Seat : 0);
            seat.y = 0f;
            return seat.sqrMagnitude > 0.01f ? seat.normalized : Vector3.back;
        }

        Quaternion FaceCamera(Vector3 position)
        {
            Vector3 toCamera = m_Camera != null ? m_Camera.transform.position - position : LocalSeatDirection();
            toCamera.y = 0f;
            return toCamera.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(-toCamera) : Quaternion.identity;
        }

        void UpdateDust(Vector3 center, float since)
        {
            const float life = 0.7f;
            bool alive = since < life;
            float u = Mathf.Clamp01(since / life);
            for (int i = 0; i < m_Dust.Length; i++)
            {
                Transform dust = m_Dust[i];
                if (!alive)
                {
                    dust.gameObject.SetActive(false);
                    continue;
                }

                float angle = i * Mathf.PI * 2f / m_Dust.Length;
                float spread = 0.35f + 1.6f * (1f - (1f - u) * (1f - u));
                dust.gameObject.SetActive(true);
                dust.position = center + new Vector3(Mathf.Cos(angle) * spread, 0.1f + u * 0.35f, Mathf.Sin(angle) * spread);
                dust.localScale = Vector3.one * Mathf.Lerp(0.42f, 0.02f, u);
            }
        }

        void HideDust()
        {
            for (int i = 0; i < m_Dust.Length; i++)
            {
                if (m_Dust[i].gameObject.activeSelf)
                {
                    m_Dust[i].gameObject.SetActive(false);
                }
            }
        }

        void UpdateSparks(Vector3 center, float since)
        {
            const float life = 0.8f;
            float u = Mathf.Clamp01(since / life);
            for (int i = 0; i < m_Sparks.Length; i++)
            {
                Transform spark = m_Sparks[i];
                bool alive = since < life;
                if (spark.gameObject.activeSelf != alive)
                {
                    spark.gameObject.SetActive(alive);
                }

                if (!alive)
                {
                    continue;
                }

                // 구 표면에 고르게 퍼지는 방향(피보나치 구)
                float y = 1f - (i + 0.5f) * 2f / m_Sparks.Length;
                float r = Mathf.Sqrt(1f - y * y);
                float a = i * 2.39996f;
                var direction = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                spark.SetPositionAndRotation(center + direction * (1.6f * (1f - (1f - u) * (1f - u))), Quaternion.Euler(since * 720f, i * 30f, since * 360f));
                spark.localScale = Vector3.one * Mathf.Lerp(0.12f, 0.01f, u);
            }
        }

        void HideSparks()
        {
            for (int i = 0; i < m_Sparks.Length; i++)
            {
                if (m_Sparks[i].gameObject.activeSelf)
                {
                    m_Sparks[i].gameObject.SetActive(false);
                }
            }
        }

        /// <summary>꽃가루: 처음 0.3초에 한꺼번에 터지고 이후 계속 흩날리며 떨어진다(시간만으로 위치를 계산).</summary>
        void UpdateConfetti(float since)
        {
            for (int i = 0; i < m_Confetti.Length; i++)
            {
                Transform piece = m_Confetti[i];
                float spawn = i < 28 ? i * 0.01f : 0.3f + (i - 28) * 0.06f;
                float age = since - spawn;
                float hash = Mathf.Repeat(Mathf.Sin(i * 12.9898f) * 43758.547f, 1f);
                float hash2 = Mathf.Repeat(Mathf.Sin(i * 78.233f) * 12543.12f, 1f);
                Vector3 start = i < 28
                    ? JarMouth() + Vector3.up * 1.7f
                    : new Vector3((hash - 0.5f) * 8f, 5.5f + hash2 * 1.5f, (hash2 - 0.5f) * 8f);
                Vector3 velocity = i < 28
                    ? new Vector3(Mathf.Cos(i * 2.39996f), 1.4f, Mathf.Sin(i * 2.39996f)) * (2.4f + hash * 1.6f)
                    : Vector3.zero;
                if (age < 0f || age > 4.5f)
                {
                    m_ConfettiRenderers[i].enabled = false;
                    continue;
                }

                // 터지는 조각은 포물선, 나머지는 하늘하늘 떨어진다
                Vector3 position = start + velocity * Mathf.Min(age, 0.9f) * (1f - Mathf.Min(age, 0.9f) * 0.45f);
                position.y -= age * (0.9f + hash * 0.5f);
                position.x += Mathf.Sin(age * 3.1f + hash * 6f) * 0.25f;
                position.z += Mathf.Cos(age * 2.7f + hash2 * 6f) * 0.25f;
                if (position.y < 0.06f)
                {
                    position.y = 0.06f; // 바닥에 내려앉는다
                }

                m_ConfettiRenderers[i].enabled = true;
                piece.SetPositionAndRotation(position, Quaternion.Euler(age * (200f + hash * 300f), age * 140f + i * 20f, age * (150f + hash2 * 200f)));
            }
        }

        void HideConfetti()
        {
            for (int i = 0; i < m_ConfettiRenderers.Length; i++)
            {
                m_ConfettiRenderers[i].enabled = false;
            }
        }

        /// <summary>경기장을 어둡게(0~1) 하고 장독대/당첨자 조명을 켠다(0~1).</summary>
        void SetLights(float dim, float winner)
        {
            Light sun = ArenaBuilder.Sun;
            if (sun != null)
            {
                if (m_SunBase < 0f)
                {
                    m_SunBase = sun.intensity;
                }

                sun.intensity = Mathf.Lerp(m_SunBase, m_SunBase * k_SunDim, dim);
            }

            m_JarSpot.enabled = dim > 0.001f;
            m_JarSpot.intensity = 70f * dim;
            m_JarSpot.transform.SetPositionAndRotation(new Vector3(0f, 7.5f, 0f), Quaternion.Euler(90f, 0f, 0f));
            m_WinnerSpot.enabled = winner > 0.001f;
            m_WinnerSpot.intensity = 55f * winner;
        }

        void HideAll()
        {
            Showing = false;
            Shake = 0f;
            Zoom = 0f;
            SetJarVisible(false);
            SetWarriorVisible(false);
            SetGoldenVisible(false);
            for (int i = 0; i < m_TicketRenderers.Length; i++)
            {
                m_TicketRenderers[i].enabled = false;
            }

            HideConfetti();
            HideDust();
            HideSparks();
            if (m_SunBase >= 0f)
            {
                SetLights(0f, 0f);
            }
            else
            {
                m_JarSpot.enabled = false;
                m_WinnerSpot.enabled = false;
            }
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float p = x - 1f;
            return 1f + c3 * p * p * p + c1 * p * p;
        }

        void OnDestroy()
        {
            m_Warrior?.Dispose();
            m_Warrior = null;
            Showing = false;
            Shake = 0f;
            Light sun = ArenaBuilder.Sun;
            if (sun != null && m_SunBase >= 0f)
            {
                sun.intensity = m_SunBase;
            }
        }
    }
}
