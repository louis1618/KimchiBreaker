using System;
using KimchiBreaker.Gameplay;
using KimchiBreaker.Net;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 1인칭 고무장갑 손. 남현 님의 LocalRubberGloveHands 프리팹(<see cref="ArtCatalog.FirstPersonHands"/>)을
    /// 메인 카메라 아래에 붙이고, 내가 재료를 때릴 때마다 그 지점으로 장갑이 쭉 늘어나며 찰싹 때린다.
    /// - 프리팹 스크립트는 일반 스크립트 영역(Assembly-CSharp)에 있어 이 어셈블리에서 직접 부를 수 없다.
    ///   그래서 Assets/Scripts/Integration/RubberGloveHandsBridge.cs 가 <see cref="SwingHandler"/> 를 등록해 연결한다.
    /// - 프리팹/연결이 없으면 <see cref="Active"/> 가 false 가 되고, 캐릭터의 기본 장갑(구 모양)이 대신 보인다.
    /// </summary>
    public sealed class FirstPersonHands : IDisposable
    {
        /// <summary>
        /// 장갑 손 인스턴스와 때린 지점을 받아 휘두르기 동작을 재생한다. 성공하면 true.
        /// Assembly-CSharp 쪽 연결 스크립트가 게임 시작 전에 등록한다.
        /// </summary>
        public static Func<GameObject, Vector3, bool> SwingHandler { get; set; }

        /// <summary>장갑 손 모델이 카메라에 붙어 있는지. false 면 캐릭터의 기본 장갑을 쓴다.</summary>
        public static bool Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active = false; // SwingHandler 는 연결 스크립트가 AfterAssembliesLoaded 에 다시 등록한다
        }

        readonly GameObject m_Instance;
        readonly Renderer[] m_Renderers;
        bool m_Visible = true;

        FirstPersonHands(GameObject instance)
        {
            m_Instance = instance;
            m_Renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < m_Renderers.Length; i++)
            {
                m_Renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            SetVisible(false);
            PlayerAvatar.LocalHitPerformed += HandleLocalHit;
            Active = true;
        }

        /// <summary>카메라에 장갑 손을 붙인다. 프리팹이나 연결 스크립트가 없으면 null.</summary>
        public static FirstPersonHands TryCreate(Transform cameraTransform)
        {
            ArtCatalog catalog = ArtCatalog.Instance;
            if (cameraTransform == null || catalog == null || catalog.FirstPersonHands == null)
            {
                return null;
            }

            if (SwingHandler == null)
            {
                Debug.LogWarning("[KimchiBreaker] 고무장갑 손 연결 스크립트(RubberGloveHandsBridge)가 없어 기본 장갑으로 표시합니다.");
                return null;
            }

            GameObject instance = null;
            try
            {
                instance = Object.Instantiate(catalog.FirstPersonHands, cameraTransform, false);
                instance.name = "FirstPersonHands";
                return new FirstPersonHands(instance);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (instance != null)
                {
                    Object.Destroy(instance);
                }

                return null;
            }
        }

        /// <summary>카메라가 내 눈에 붙어 있을 때만 보이게 한다(탑뷰/연출 중에는 숨김).</summary>
        public void SetVisible(bool visible)
        {
            if (visible == m_Visible || m_Instance == null)
            {
                return;
            }

            m_Visible = visible;
            for (int i = 0; i < m_Renderers.Length; i++)
            {
                if (m_Renderers[i] != null)
                {
                    m_Renderers[i].enabled = visible;
                }
            }
        }

        void HandleLocalHit(PlayerAvatar avatar, Vector3 point, IKimchiHittable hittable)
        {
            Func<GameObject, Vector3, bool> handler = SwingHandler;
            if (!m_Visible || m_Instance == null || handler == null)
            {
                return;
            }

            try
            {
                handler(m_Instance, point);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        public void Dispose()
        {
            PlayerAvatar.LocalHitPerformed -= HandleLocalHit;
            Active = false;
            if (m_Instance != null)
            {
                Object.Destroy(m_Instance);
            }
        }
    }
}
