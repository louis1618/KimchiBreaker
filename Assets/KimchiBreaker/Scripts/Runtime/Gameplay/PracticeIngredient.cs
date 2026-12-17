using KimchiBreaker.Core;
using KimchiBreaker.Net;
using KimchiBreaker.Presentation;
using Unity.Netcode;
using UnityEngine;

namespace KimchiBreaker.Gameplay
{
    /// <summary>
    /// 네트워크 재료(배추). 겉모습은 남현 님의 배추 모델(<see cref="ArtCatalog.NapaCabbage"/>)을 쓰고,
    /// 맞을수록 빨갛게 양념이 배어 든다. 모델이 없으면 공 모양으로 대신한다.
    /// 서버만 체력을 알고, 클라이언트에는 양념 진행도(0~255)만 보낸다.
    /// 충돌체는 프리팹의 캡슐(길이 방향 Z)이고, 모델은 그 캡슐에 맞춰 눕힌다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PracticeIngredient : NetworkBehaviour, IKimchiHittable
    {
        /// <summary>타격 판정 반지름(서버 거리 검사와 클릭 지점 허용 범위). 캡슐 충돌체를 감싸는 크기.</summary>
        const float k_Radius = 0.4f;
        /// <summary>배추 모델 길이(m). 프리팹 캡슐 충돌체(높이 0.8, 반지름 0.24)와 맞춘다.</summary>
        const float k_CabbageLength = 0.8f;
        const float k_MaxHealth = 10f;
        const float k_HitImpulse = 1.2f;

        static readonly Color s_Raw = new Color(0.92f, 0.96f, 0.82f);
        static readonly Color s_Seasoned = new Color(0.97f, 0.62f, 0.66f);
        static readonly Color s_Kimchi = new Color(0.78f, 0.08f, 0.06f);
        static readonly Color s_Gold = new Color(1f, 0.8f, 0.2f);
        static readonly Color s_CabbageKimchi = new Color(0.86f, 0.16f, 0.1f);
        static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int s_ColorId = Shader.PropertyToID("_Color");

        readonly NetworkVariable<byte> m_Seasoning = new NetworkVariable<byte>();
        readonly NetworkVariable<byte> m_KimchiValue = new NetworkVariable<byte>(1);

        Rigidbody m_Body;
        Renderer m_Renderer;
        Renderer[] m_ModelRenderers;
        Color[][] m_ModelColors;
        MaterialPropertyBlock m_Block;
        float m_Health = k_MaxHealth;
        bool m_Consumed;

        public bool CanBeHit => IsSpawned && !m_Consumed;

        public Vector3 HitCenter => transform.position;

        public float HitRadius => k_Radius;

        /// <summary>양념 진행도(0~1). 모든 피어에서 읽을 수 있다.</summary>
        public float Seasoning => m_Seasoning.Value / 255f;

        void Awake()
        {
            m_Body = GetComponent<Rigidbody>();
            if (!TryCreateCabbage())
            {
                m_Renderer = RuntimeVisuals.CreatePart(PrimitiveType.Sphere, transform, "Visual", Vector3.zero, Vector3.one * 0.6f, s_Raw);
            }
        }

        bool TryCreateCabbage()
        {
            ArtCatalog catalog = ArtCatalog.Instance;
            if (catalog == null || catalog.NapaCabbage == null)
            {
                return false;
            }

            GameObject visual = ArtVisuals.CloneVisual(catalog.NapaCabbage, transform, "Visual");
            if (visual == null)
            {
                return false;
            }

            ArtVisuals.AlignLongestAxisToZ(visual);
            ArtVisuals.FitUniform(visual, k_CabbageLength, bottomAtOrigin: false);

            // 원래 색(잎마다 다름)을 기억해 두고, 양념 진행도에 따라 머티리얼별로 빨갛게 물들인다(머티리얼 복제 없음).
            m_ModelRenderers = visual.GetComponentsInChildren<Renderer>(true);
            m_ModelColors = new Color[m_ModelRenderers.Length][];
            for (int i = 0; i < m_ModelRenderers.Length; i++)
            {
                Material[] materials = m_ModelRenderers[i].sharedMaterials;
                m_ModelColors[i] = new Color[materials.Length];
                for (int m = 0; m < materials.Length; m++)
                {
                    m_ModelColors[i][m] = BaseColorOf(materials[m]);
                }
            }

            m_Block = new MaterialPropertyBlock();
            return true;
        }

        static Color BaseColorOf(Material material)
        {
            if (material == null)
            {
                return Color.white;
            }

            if (material.HasProperty(s_BaseColorId))
            {
                return material.GetColor(s_BaseColorId);
            }

            return material.HasProperty(s_ColorId) ? material.GetColor(s_ColorId) : Color.white;
        }

        public override void OnNetworkSpawn()
        {
            m_Seasoning.OnValueChanged += HandleVisualChanged;
            m_KimchiValue.OnValueChanged += HandleVisualChanged;
            RefreshColor();
        }

        public override void OnNetworkDespawn()
        {
            m_Seasoning.OnValueChanged -= HandleVisualChanged;
            m_KimchiValue.OnValueChanged -= HandleVisualChanged;
        }

        /// <summary>[서버 전용] 생성 직후 값을 정한다(스폰 전에 호출).</summary>
        public void ServerConfigure(int kimchiValue)
        {
            m_KimchiValue.Value = (byte)Mathf.Clamp(kimchiValue, 1, GameRules.MaxKimchiPerAward);
        }

        public void ServerApplyHit(in HitContext hit)
        {
            if (!IsServer || m_Consumed)
            {
                return;
            }

            float damage = hit.AttackerSkill == SkillId.FlameGloves ? 1.75f : 1f;
            m_Health = Mathf.Max(0f, m_Health - damage);
            m_Seasoning.Value = (byte)Mathf.RoundToInt(255f * (1f - m_Health / k_MaxHealth));

            if (m_Body != null && !m_Body.isKinematic)
            {
                Vector3 push = hit.Direction.sqrMagnitude > 0.0001f ? hit.Direction.normalized : Vector3.up;
                m_Body.AddForceAtPosition((push + Vector3.up * 0.6f) * k_HitImpulse, hit.Point, ForceMode.Impulse);
            }

            if (m_Health <= 0f)
            {
                m_Consumed = true; // 같은 프레임에 들어온 다른 막타는 무시한다
                MatchNetwork match = MatchNetwork.Instance;
                if (match != null)
                {
                    match.ServerAwardKimchi(hit.AttackerClientId, m_KimchiValue.Value);
                }

                NetworkObject.Despawn(true);
            }
        }

        void FixedUpdate()
        {
            // 포대 밖으로 떨어진 재료는 서버가 정리한다.
            if (IsServer && IsSpawned && !m_Consumed && transform.position.y < -5f)
            {
                m_Consumed = true;
                NetworkObject.Despawn(true);
            }
        }

        void HandleVisualChanged(byte previous, byte current) => RefreshColor();

        void RefreshColor()
        {
            float t = m_Seasoning.Value / 255f;
            bool golden = m_KimchiValue.Value > 1;
            if (m_ModelRenderers != null)
            {
                RefreshCabbageColor(t, golden);
                return;
            }

            Color color = t < 0.5f ? Color.Lerp(s_Raw, s_Seasoned, t * 2f) : Color.Lerp(s_Seasoned, s_Kimchi, (t - 0.5f) * 2f);
            if (golden)
            {
                color = Color.Lerp(color, s_Gold, 0.5f);
            }

            RuntimeVisuals.SetColor(m_Renderer, color);
        }

        void RefreshCabbageColor(float seasoning, bool golden)
        {
            // 양념은 겉잎부터 배어 들게: 처음엔 살짝, 반 이상 맞으면 확 빨개진다.
            float amount = Mathf.SmoothStep(0f, 1f, seasoning) * 0.85f;
            for (int i = 0; i < m_ModelRenderers.Length; i++)
            {
                Renderer renderer = m_ModelRenderers[i];
                if (renderer == null)
                {
                    continue;
                }

                Color[] originals = m_ModelColors[i];
                for (int m = 0; m < originals.Length; m++)
                {
                    Color color = Color.Lerp(originals[m], s_CabbageKimchi, amount);
                    if (golden)
                    {
                        color = Color.Lerp(color, s_Gold, 0.45f);
                    }

                    m_Block.Clear();
                    m_Block.SetColor(s_BaseColorId, color);
                    m_Block.SetColor(s_ColorId, color);
                    renderer.SetPropertyBlock(m_Block, m);
                }
            }
        }
    }
}
