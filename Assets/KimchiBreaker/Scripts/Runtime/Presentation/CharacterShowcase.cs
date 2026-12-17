using KimchiBreaker.Core;
using UnityEngine;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 캐릭터 선택 화면의 3D 무대. 경기장과 멀리 떨어진 곳에 작은 무대(원형 단상 + 조명)를 만들고,
    /// 전용 카메라가 그 무대만 찍어 <see cref="Texture"/> 에 그린다. 화면(UI)은 이 텍스처를 가운데에 크게 띄운다.
    /// - 전용 레이어(<see cref="Layer"/>)를 써서 메인 카메라에는 보이지 않는다.
    /// - 각 PC 가 따로 그리는 연출이라 네트워크와 무관하다. 선택 결과만 서버에 요청한다(GameUI).
    /// - 화면이 닫혀 있으면 카메라를 꺼서 비용이 들지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterShowcase : MonoBehaviour
    {
        /// <summary>무대 전용 레이어. 메인 카메라의 cullingMask 에서 빠진다.</summary>
        public const int Layer = 31;

        /// <summary>렌더 텍스처 비율(가로/세로). UI 의 무대 칸도 같은 비율로 맞춘다.</summary>
        public const float Aspect = 0.9f;

        const int k_TextureHeight = 1200;
        const float k_FieldOfView = 26f;
        const float k_PodiumTop = 0.16f;
        const float k_SwapSeconds = 0.45f;
        const float k_CheerSeconds = 1.6f;

        // 경기장(원점)과 충분히 떨어진 곳: 서로의 조명/그림자가 섞이지 않는다.
        static readonly Vector3 s_StageOrigin = new Vector3(-400f, 0f, 0f);
        static readonly Color s_Backdrop = new Color(0.16f, 0.09f, 0.06f);
        static readonly Color s_Floor = new Color(0.26f, 0.15f, 0.1f);
        static readonly Color s_PodiumSide = new Color(1f, 0.957f, 0.871f);
        static readonly Color s_PodiumTop = new Color(1f, 0.36f, 0.58f);
        static readonly Color s_Ring = new Color(1f, 0.79f, 0.24f);

        Camera m_Camera;
        RenderTexture m_Texture;
        Transform m_Stage;
        Transform m_Turntable;
        Light m_Spot;
        CharacterRig[] m_Rigs;
        bool[] m_Failed;
        Renderer m_Fallback;
        int m_Shown = -1;
        float m_SwapTime = -10f;
        float m_CheerUntil;
        float m_DragYaw;
        float m_DragVelocity;
        bool m_Dragging;
        float m_CameraHeight = 1.5f;
        bool m_Active;

        /// <summary>무대를 찍은 텍스처. UI 배경으로 쓴다.</summary>
        public RenderTexture Texture => m_Texture;

        /// <summary>지금 무대에 서 있는 캐릭터 번호(-1 이면 없음).</summary>
        public int Shown => m_Shown;

        public static CharacterShowcase Create()
        {
            var go = new GameObject("CharacterShowcase");
            DontDestroyOnLoad(go);
            return go.AddComponent<CharacterShowcase>();
        }

        void Awake()
        {
            m_Rigs = new CharacterRig[CharacterCatalog.PlayableCount];
            m_Failed = new bool[CharacterCatalog.PlayableCount];
            // 경기장 해(Directional Light)가 캐릭터 정면을 비추도록 무대를 반대로 돌려 세운다.
            transform.SetPositionAndRotation(s_StageOrigin, Quaternion.Euler(0f, 180f, 0f));
            BuildStage();
            BuildCamera();
            SetActive(false);
        }

        void BuildStage()
        {
            m_Stage = new GameObject("Stage").transform;
            m_Stage.SetParent(transform, false);

            // 바닥과 원형 단상(크림색 옆면 + 핑크 윗면 + 금색 테)
            RuntimeVisuals.CreatePart(PrimitiveType.Cylinder, m_Stage, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(14f, 0.05f, 14f), s_Floor);
            RuntimeVisuals.CreatePart(PrimitiveType.Cylinder, m_Stage, "Ring", new Vector3(0f, 0.03f, 0f), new Vector3(2.5f, 0.03f, 2.5f), s_Ring);
            RuntimeVisuals.CreatePart(PrimitiveType.Cylinder, m_Stage, "Podium", new Vector3(0f, 0.07f, 0f), new Vector3(2.2f, 0.07f, 2.2f), s_PodiumSide);
            RuntimeVisuals.CreatePart(PrimitiveType.Cylinder, m_Stage, "PodiumTop", new Vector3(0f, k_PodiumTop - 0.01f, 0f), new Vector3(1.96f, 0.01f, 1.96f), s_PodiumTop);

            // 뒤쪽에 둥글게 늘어선 장독(실루엣) + 단상 주변 배추 몇 포기
            for (int i = 0; i < 9; i++)
            {
                float angle = Mathf.Lerp(-80f, 80f, i / 8f) * Mathf.Deg2Rad;
                float jarHeight = 0.45f + (i % 3) * 0.15f;
                var position = new Vector3(Mathf.Sin(angle) * 5f, jarHeight * 0.5f, -Mathf.Cos(angle) * 5f);
                float width = 0.75f + (i % 2) * 0.2f;
                Color clay = Color.Lerp(new Color(0.3f, 0.17f, 0.1f), new Color(0.4f, 0.23f, 0.13f), (i % 3) / 2f);
                RuntimeVisuals.CreatePart(PrimitiveType.Sphere, m_Stage, "Jar" + i, position, new Vector3(width, jarHeight * 1.15f, width), clay);
                // 장독 입구와 뚜껑
                float top = jarHeight * 1.075f;
                RuntimeVisuals.CreatePart(PrimitiveType.Cylinder, m_Stage, "JarNeck" + i, new Vector3(position.x, top, position.z), new Vector3(width * 0.5f, 0.05f, width * 0.5f), clay * 0.85f);
                RuntimeVisuals.CreatePart(PrimitiveType.Sphere, m_Stage, "JarLid" + i, new Vector3(position.x, top + 0.05f, position.z), new Vector3(width * 0.62f, 0.12f, width * 0.62f), clay * 0.7f);
            }

            PlaceCabbage(new Vector3(-1.05f, 0f, -1.25f), 35f);
            PlaceCabbage(new Vector3(1.1f, 0f, -0.95f), -50f);
            PlaceCabbage(new Vector3(0.55f, 0f, -1.7f), 80f);

            m_Turntable = new GameObject("Turntable").transform;
            m_Turntable.SetParent(m_Stage, false);
            m_Turntable.localPosition = new Vector3(0f, k_PodiumTop, 0f);

            // 위 앞쪽에서 비추는 무대 조명 + 뒤에서 윤곽을 살리는 분홍 조명 + 앞쪽 은은한 보조광
            m_Spot = CreateLight(LightType.Spot, "KeyLight", new Vector3(0.8f, 4.6f, 3.2f), new Color(1f, 0.95f, 0.86f), 28f, 12f);
            m_Spot.spotAngle = 48f;
            m_Spot.innerSpotAngle = 30f;
            m_Spot.shadows = LightShadows.Soft;
            m_Spot.transform.LookAt(m_Stage.TransformPoint(new Vector3(0f, 0.7f, 0f)));
            CreateLight(LightType.Point, "RimLight", new Vector3(-1.2f, 2.4f, -1.6f), new Color(1f, 0.45f, 0.65f), 7f, 6f);
            CreateLight(LightType.Point, "FillLight", new Vector3(-1.8f, 1.4f, 2.6f), new Color(0.75f, 0.85f, 1f), 3f, 7f);

            ArtVisuals.SetLayerRecursively(m_Stage.gameObject, Layer);
        }

        void PlaceCabbage(Vector3 localPosition, float yaw)
        {
            ArtCatalog catalog = ArtCatalog.Instance;
            if (catalog == null || catalog.NapaCabbage == null)
            {
                return;
            }

            var anchor = new GameObject("Cabbage").transform;
            anchor.SetParent(m_Stage, false);
            anchor.SetLocalPositionAndRotation(localPosition, Quaternion.Euler(0f, yaw, 0f));
            GameObject visual = ArtVisuals.CloneVisual(catalog.NapaCabbage, anchor, "Visual");
            if (visual != null)
            {
                ArtVisuals.AlignLongestAxisToZ(visual);
                ArtVisuals.FitUniform(visual, 0.75f, bottomAtOrigin: true);
            }
        }

        Light CreateLight(LightType type, string name, Vector3 localPosition, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(m_Stage, false);
            go.transform.localPosition = localPosition;
            var light = go.AddComponent<Light>();
            light.type = type;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.cullingMask = 1 << Layer;
            return light;
        }

        void BuildCamera()
        {
            int height = k_TextureHeight;
            int width = Mathf.RoundToInt(height * Aspect);
            m_Texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "CharacterShowcase",
                antiAliasing = 4,
                hideFlags = HideFlags.HideAndDontSave,
            };
            m_Texture.Create();

            var cameraObject = new GameObject("ShowcaseCamera");
            cameraObject.transform.SetParent(transform, false);
            m_Camera = cameraObject.AddComponent<Camera>();
            m_Camera.targetTexture = m_Texture;
            m_Camera.cullingMask = 1 << Layer;
            m_Camera.clearFlags = CameraClearFlags.SolidColor;
            m_Camera.backgroundColor = s_Backdrop;
            m_Camera.fieldOfView = k_FieldOfView;
            m_Camera.nearClipPlane = 0.1f;
            m_Camera.farClipPlane = 30f;
            m_Camera.depth = -20f;
            m_Camera.allowHDR = false;
            PlaceCamera(1.5f, true);
        }

        /// <summary>화면이 열려 있을 때만 그린다.</summary>
        public void SetActive(bool active)
        {
            m_Active = active;
            if (m_Camera != null)
            {
                m_Camera.enabled = active;
            }

            if (m_Stage != null)
            {
                m_Stage.gameObject.SetActive(active);
            }
        }

        /// <summary>캐릭터를 무대에 세운다. 바뀌면 통통 튀며 등장하고 손을 흔든다.</summary>
        public void Show(int character)
        {
            if (!CharacterCatalog.IsValid(character) || character == m_Shown)
            {
                return;
            }

            if (m_Shown >= 0 && m_Rigs[m_Shown] != null)
            {
                m_Rigs[m_Shown].SetVisible(false);
            }

            m_Shown = character;
            m_SwapTime = Time.unscaledTime;
            m_DragYaw = -28f; // 살짝 옆을 보다가 정면으로 돌아오는 등장
            m_DragVelocity = 0f;

            CharacterRig rig = GetRig(character);
            if (m_Fallback != null)
            {
                m_Fallback.enabled = rig == null;
            }

            if (rig == null)
            {
                EnsureFallback();
                return;
            }

            rig.SetVisible(true);
            rig.SetBase(CharacterAnim.Cheer);
            rig.SetBaseExpression(Expression.Neutral);
            rig.ShowExpression(Expression.Excited, 1.2f);
            m_CheerUntil = Time.unscaledTime + 1.1f;
        }

        /// <summary>선택 확정 연출(환호 + 웃음 + 튕김).</summary>
        public void Celebrate()
        {
            CharacterRig rig = m_Shown >= 0 ? m_Rigs[m_Shown] : null;
            m_SwapTime = Time.unscaledTime;
            if (rig != null)
            {
                rig.SetBase(CharacterAnim.Cheer);
                rig.ShowExpression(Expression.Laugh, k_CheerSeconds);
                m_CheerUntil = Time.unscaledTime + k_CheerSeconds;
            }
        }

        /// <summary>마우스로 끌어 돌리기(픽셀 단위 가로 이동량).</summary>
        public void Drag(float deltaPixels)
        {
            m_Dragging = true;
            float delta = Mathf.Clamp(deltaPixels, -200f, 200f) * 0.45f;
            m_DragYaw = Mathf.Clamp(m_DragYaw + delta, -720f, 720f);
            m_DragVelocity = delta / Mathf.Max(0.001f, Time.unscaledDeltaTime);
        }

        public void EndDrag() => m_Dragging = false;

        CharacterRig GetRig(int character)
        {
            if (m_Rigs[character] != null || m_Failed[character])
            {
                return m_Rigs[character];
            }

            CharacterProfile profile = CharacterCatalog.Get(character);
            m_Turntable.localScale = Vector3.one; // 크기 보정 측정이 튕김 연출의 영향을 받지 않게
            CharacterRig rig = CharacterRig.TryCreate(profile, m_Turntable, profile.Height);
            if (rig == null)
            {
                m_Failed[character] = true;
                return null;
            }

            rig.SetFirstPerson(false);
            ArtVisuals.SetLayerRecursively(rig.Root.gameObject, Layer);
            m_Rigs[character] = rig;
            return rig;
        }

        void EnsureFallback()
        {
            if (m_Fallback == null)
            {
                m_Fallback = RuntimeVisuals.CreatePart(PrimitiveType.Capsule, m_Turntable, "Fallback", new Vector3(0f, 0.75f, 0f), new Vector3(0.7f, 0.75f, 0.7f), s_PodiumTop);
                m_Fallback.gameObject.layer = Layer;
            }

            m_Fallback.enabled = true;
        }

        void Update()
        {
            if (!m_Active)
            {
                return;
            }

            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float now = Time.unscaledTime;

            // 등장/확정 때 통통 튀는 크기 변화(살짝 눌렸다가 튀어 오름)
            float swap = Mathf.Clamp01((now - m_SwapTime) / k_SwapSeconds);
            float squash = swap < 1f ? Mathf.Sin(swap * Mathf.PI * 2.5f) * (1f - swap) * 0.12f : 0f;
            m_Turntable.localScale = new Vector3(1f - squash * 0.5f, 1f + squash, 1f - squash * 0.5f);

            // 회전: 끌면 따라 돌고, 놓으면 관성 후 천천히 정면 근처로 돌아와 좌우로 살랑인다.
            if (!m_Dragging)
            {
                m_DragVelocity = Mathf.MoveTowards(m_DragVelocity, 0f, 900f * deltaTime);
                m_DragYaw += m_DragVelocity * deltaTime;
                float nearest = Mathf.Round(m_DragYaw / 360f) * 360f;
                m_DragYaw = Mathf.Lerp(m_DragYaw, nearest, 1f - Mathf.Exp(-2.2f * deltaTime));
            }

            float sway = Mathf.Sin(now * 0.7f) * 14f;
            m_Turntable.localRotation = Quaternion.Euler(0f, m_DragYaw + sway, 0f);

            CharacterRig rig = m_Shown >= 0 ? m_Rigs[m_Shown] : null;
            if (rig != null)
            {
                if (m_CheerUntil > 0f && now >= m_CheerUntil)
                {
                    m_CheerUntil = 0f;
                    rig.SetBase(CharacterAnim.Idle);
                }

                rig.Tick(deltaTime);
            }

            float height = m_Shown >= 0 ? CharacterCatalog.Get(m_Shown).Height : 1.5f;
            PlaceCamera(height, false);
        }

        void LateUpdate()
        {
            if (m_Active && m_Shown >= 0 && m_Rigs[m_Shown] != null)
            {
                m_Rigs[m_Shown].ApplyLook();
            }
        }

        /// <summary>캐릭터 키에 맞춰 전신이 꽉 차게 카메라 거리를 맞춘다(부드럽게).</summary>
        void PlaceCamera(float characterHeight, bool immediate)
        {
            m_CameraHeight = immediate ? characterHeight : Mathf.Lerp(m_CameraHeight, characterHeight, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
            // 화면 아래쪽 이름판(약 25%)에 발이 가리지 않게 캐릭터를 화면 위쪽 63% 안에 담는다.
            float frame = m_CameraHeight / 0.63f;
            float distance = frame * 0.5f / Mathf.Tan(k_FieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector3 focus = new Vector3(0f, k_PodiumTop + m_CameraHeight * 0.365f, 0f);
            Vector3 position = focus + new Vector3(0f, m_CameraHeight * 0.1f, distance);
            Transform t = m_Camera.transform;
            t.localPosition = position;
            t.localRotation = Quaternion.LookRotation(focus - position);
        }

        void OnDestroy()
        {
            if (m_Rigs != null)
            {
                for (int i = 0; i < m_Rigs.Length; i++)
                {
                    m_Rigs[i]?.Dispose();
                    m_Rigs[i] = null;
                }
            }

            if (m_Camera != null)
            {
                m_Camera.targetTexture = null;
            }

            if (m_Texture != null)
            {
                m_Texture.Release();
                Destroy(m_Texture);
                m_Texture = null;
            }
        }
    }
}
