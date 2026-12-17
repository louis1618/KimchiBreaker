using KimchiBreaker.Core;
using KimchiBreaker.Net;
using UnityEngine;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 카메라 연출.
    /// - 메뉴: 경기장 주변을 천천히 돈다.
    /// - 대기실: 김장포대 전체를 비추는 탑뷰.
    /// - 라운드 시작: 탑뷰에서 내 자리의 1인칭 시점으로 줌인.
    /// - 라운드 진행: 1인칭.
    /// - 정산/추첨: 내 자리 어깨 너머에서 가운데 장독대와 김치전사를 비추는 중계 시점(<see cref="LotteryStage"/> 가 초점/줌/흔들림을 알려 준다).
    /// - 결과: 중계 시점에서 다시 1인칭으로 부드럽게 돌아온다.
    /// - 피날레: 최종 승자를 3인칭으로 클로즈업.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class CameraDirector : MonoBehaviour
    {
        const float k_IntroZoomSeconds = 2.5f;

        static readonly Vector3 s_TopViewPosition = new Vector3(0f, 15f, -6f);
        static readonly Quaternion s_TopViewRotation = Quaternion.Euler(68f, 0f, 0f);

        Camera m_Camera;
        FirstPersonHands m_Hands;
        float m_MenuAngle;
        Vector3 m_StagePosition;
        Quaternion m_StageRotation = Quaternion.identity;
        bool m_StageStarted;

        public Camera Camera => m_Camera;

        public static CameraDirector Create()
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            var camera = go.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 200f;
            camera.fieldOfView = 70f;
            camera.cullingMask &= ~(1 << CharacterShowcase.Layer); // 캐릭터 선택 무대는 전용 카메라만 본다
            go.AddComponent<AudioListener>();
            return go.AddComponent<CameraDirector>();
        }

        void Awake()
        {
            m_Camera = GetComponent<Camera>();
            transform.SetPositionAndRotation(s_TopViewPosition, s_TopViewRotation);
            m_Hands = FirstPersonHands.TryCreate(transform);
        }

        void OnDestroy()
        {
            m_Hands?.Dispose();
            m_Hands = null;
        }

        void LateUpdate()
        {
            MatchNetwork match = MatchNetwork.Instance;
            PlayerAvatar local = PlayerAvatar.Local;
            float deltaTime = Time.unscaledDeltaTime;

            if (match == null || !match.IsSpawned)
            {
                m_Hands?.SetVisible(false);
                UpdateMenuOrbit(deltaTime);
                return;
            }

            MatchSnapshot snapshot = match.Snapshot;
            bool pov = false;
            if (snapshot.Phase != MatchPhase.RoundSettlement && snapshot.Phase != MatchPhase.Lottery && snapshot.Phase != MatchPhase.RoundResult)
            {
                m_StageStarted = false; // 중단 후 다시 정산이 시작되면 현재 위치에서 새로 출발
            }

            switch (snapshot.Phase)
            {
                case MatchPhase.Lobby:
                    pov = false;
                    MoveTowards(s_TopViewPosition, s_TopViewRotation, deltaTime, 4f);
                    break;

                case MatchPhase.RoundIntro:
                    if (local != null)
                    {
                        float elapsed = (float)(match.ServerNow - snapshot.PhaseStartTime);
                        float t = Mathf.Clamp01(elapsed / k_IntroZoomSeconds);
                        pov = t >= 0.85f; // 줌인이 거의 끝나면 1인칭으로 전환
                        t = t * t * (3f - 2f * t); // 부드럽게 가속/감속
                        Transform eye = local.Eye;
                        transform.SetPositionAndRotation(
                            Vector3.Lerp(s_TopViewPosition, eye.position, t),
                            Quaternion.Slerp(s_TopViewRotation, eye.rotation, t));
                    }

                    break;

                case MatchPhase.RoundSettlement:
                case MatchPhase.Lottery:
                    UpdateStageCamera(local, deltaTime, ref pov);
                    break;

                case MatchPhase.RoundResult:
                    if (local != null && m_StageStarted)
                    {
                        // 중계 시점에서 내 눈 위치로 부드럽게 돌아온다
                        MoveTowards(local.Eye.position, local.Eye.rotation, deltaTime, 5f);
                        if ((transform.position - local.Eye.position).sqrMagnitude < 0.05f * 0.05f)
                        {
                            m_StageStarted = false;
                        }

                        pov = (transform.position - local.Eye.position).sqrMagnitude < 0.45f * 0.45f;
                    }
                    else if (local != null)
                    {
                        pov = true;
                        transform.SetPositionAndRotation(local.Eye.position, local.Eye.rotation);
                    }

                    break;

                case MatchPhase.Finale:
                    if (PlayerAvatar.TryGet(snapshot.MatchWinnerId, out PlayerAvatar winner))
                    {
                        pov = false;
                        Transform body = winner.transform;
                        Vector3 focus = body.position + Vector3.up * 1.4f;
                        float orbit = (float)(match.ServerNow - snapshot.PhaseStartTime) * 12f;
                        Vector3 offset = Quaternion.Euler(0f, body.eulerAngles.y + 20f + orbit, 0f) * new Vector3(0f, 0.5f, 3f);
                        MoveTowards(focus + offset, Quaternion.LookRotation(focus - (focus + offset)), deltaTime, 3f);
                    }
                    else
                    {
                        pov = false;
                        MoveTowards(s_TopViewPosition, s_TopViewRotation, deltaTime, 4f);
                    }

                    break;

                default:
                    if (local != null)
                    {
                        pov = true;
                        transform.SetPositionAndRotation(local.Eye.position, local.Eye.rotation);
                    }
                    else
                    {
                        MoveTowards(s_TopViewPosition, s_TopViewRotation, deltaTime, 4f);
                    }

                    break;
            }

            // 내 캐릭터는 카메라가 실제로 내 눈에 붙어 있을 때만 숨긴다(그림자만 남김).
            if (local != null)
            {
                local.SetThirdPersonView(!pov);
            }

            m_Hands?.SetVisible(pov && local != null);
        }

        /// <summary>정산/추첨 중계 시점: 내 자리 뒤 위쪽 어깨 너머에서 가운데를 본다.</summary>
        void UpdateStageCamera(PlayerAvatar local, float deltaTime, ref bool pov)
        {
            Vector3 seat = GameArena.SeatPosition(local != null ? local.Seat : 0);
            seat.y = 0f;
            Vector3 outward = seat.sqrMagnitude > 0.01f ? seat.normalized : Vector3.back;
            Vector3 look = -outward;
            Vector3 right = Vector3.Cross(Vector3.up, look).normalized;

            Vector3 focus = LotteryStage.Focus;
            Vector3 basePosition = outward * 8.4f + Vector3.up * 3.5f + right * 1.25f;
            Vector3 target = Vector3.Lerp(basePosition, focus, Mathf.Clamp01(LotteryStage.Zoom) * 0.45f);
            Quaternion rotation = Quaternion.LookRotation(focus - target);

            if (!m_StageStarted)
            {
                m_StageStarted = true;
                m_StagePosition = transform.position;
                m_StageRotation = transform.rotation;
            }

            float blend = 1f - Mathf.Exp(-3.2f * deltaTime);
            m_StagePosition = Vector3.Lerp(m_StagePosition, target, blend);
            m_StageRotation = Quaternion.Slerp(m_StageRotation, rotation, blend);

            // 화면 흔들림(김치전사 착지, 당첨 순간)
            float shake = Mathf.Clamp01(LotteryStage.Shake);
            Vector3 offset = Vector3.zero;
            Quaternion wobble = Quaternion.identity;
            if (shake > 0.001f)
            {
                float time = Time.unscaledTime * 22f;
                offset = new Vector3(Mathf.PerlinNoise(time, 0.1f) - 0.5f, Mathf.PerlinNoise(0.3f, time) - 0.5f, 0f) * (0.35f * shake);
                wobble = Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(time, 5.7f) - 0.5f) * 5f * shake);
            }

            transform.SetPositionAndRotation(m_StagePosition + m_StageRotation * offset, m_StageRotation * wobble);

            // 카메라가 아직 내 머리 근처면 1인칭 상태를 유지한다(머리 안이 보이지 않게)
            pov = local != null && (transform.position - local.Eye.position).sqrMagnitude < 0.7f * 0.7f;
        }

        void UpdateMenuOrbit(float deltaTime)
        {
            m_MenuAngle = Mathf.Repeat(m_MenuAngle + deltaTime * 6f, 360f);
            Vector3 position = Quaternion.Euler(0f, m_MenuAngle, 0f) * new Vector3(0f, 7f, -11f);
            Quaternion rotation = Quaternion.LookRotation(-position + Vector3.up * 0.5f);
            MoveTowards(position, rotation, deltaTime, 2f);
        }

        void MoveTowards(Vector3 position, Quaternion rotation, float deltaTime, float speed)
        {
            float blend = 1f - Mathf.Exp(-speed * deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, position, blend),
                Quaternion.Slerp(transform.rotation, rotation, blend));
        }
    }
}
