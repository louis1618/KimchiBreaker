using System;
using KimchiBreaker.Core;
using UnityEngine;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 플레이어 캐릭터 겉모습.
    /// - 캐릭터 모델(<see cref="CharacterRig"/>)이 있으면 모델을 쓰고, 없으면 기본 도형(캡슐 몸통 + 머리)으로 대신한다.
    /// - 1인칭(내 캐릭터)에서는 몸을 그림자로만 남기고, 화면에는 빨간 고무장갑 손만 보인다.
    /// 네트워크 코드는 고개 각도/동작/표정만 알려 주므로, 겉모습은 이 클래스만 바꾸면 된다.
    /// </summary>
    public sealed class AvatarVisuals : IDisposable
    {
        static readonly Color[] s_SeatColors =
        {
            new Color(0.95f, 0.45f, 0.55f),
            new Color(0.35f, 0.65f, 0.95f),
            new Color(0.45f, 0.85f, 0.45f),
            new Color(0.98f, 0.78f, 0.3f),
        };

        static readonly Color s_Glove = new Color(0.86f, 0.1f, 0.12f);
        static readonly Color s_Skin = new Color(1f, 0.86f, 0.72f);

        /// <summary>1인칭 카메라 높이. 캐릭터 키와 무관하게 모두 같다(공정성, 서버 타격 판정과 일치).</summary>
        public const float EyeHeight = HitGeometry.EyeHeight;

        readonly GameObject m_Root;
        readonly Transform m_Head;
        readonly Transform m_LeftHand;
        readonly Transform m_RightHand;
        readonly Renderer m_Body;
        readonly Renderer m_HeadRenderer;
        readonly Renderer m_Nose;
        readonly Renderer m_LeftGlove;
        readonly Renderer m_RightGlove;
        readonly Vector3 m_LeftRest = new Vector3(-0.32f, -0.32f, 0.45f);
        readonly Vector3 m_RightRest = new Vector3(0.32f, -0.32f, 0.45f);

        CharacterRig m_Rig;
        int m_Character = -1;
        bool m_FirstPerson;
        float m_LeftPunch;
        float m_RightPunch;
        bool m_NextIsRight = true;

        public AvatarVisuals(Transform owner)
        {
            m_Root = new GameObject("Visuals");
            m_Root.transform.SetParent(owner, false);

            m_Body = RuntimeVisuals.CreatePart(PrimitiveType.Capsule, m_Root.transform, "Body", new Vector3(0f, 0.75f, 0f), new Vector3(0.7f, 0.75f, 0.7f), s_SeatColors[0]);

            var head = new GameObject("Head");
            m_Head = head.transform;
            m_Head.SetParent(m_Root.transform, false);
            m_Head.localPosition = new Vector3(0f, EyeHeight, 0f);
            m_HeadRenderer = RuntimeVisuals.CreatePart(PrimitiveType.Sphere, m_Head, "HeadMesh", Vector3.zero, Vector3.one * 0.5f, s_Skin);
            m_Nose = RuntimeVisuals.CreatePart(PrimitiveType.Cube, m_Head, "Nose", new Vector3(0f, 0f, 0.26f), new Vector3(0.08f, 0.08f, 0.1f), s_Skin);

            m_LeftGlove = RuntimeVisuals.CreatePart(PrimitiveType.Sphere, m_Head, "LeftGlove", m_LeftRest, new Vector3(0.18f, 0.14f, 0.24f), s_Glove);
            m_RightGlove = RuntimeVisuals.CreatePart(PrimitiveType.Sphere, m_Head, "RightGlove", m_RightRest, new Vector3(0.18f, 0.14f, 0.24f), s_Glove);
            m_LeftHand = m_LeftGlove.transform;
            m_RightHand = m_RightGlove.transform;

            var eye = new GameObject("Eye");
            Eye = eye.transform;
            Eye.SetParent(m_Head, false);
            Eye.localPosition = new Vector3(0f, 0f, 0.05f);
            RefreshVisibility();
        }

        /// <summary>1인칭 카메라가 붙을 위치.</summary>
        public Transform Eye { get; }

        /// <summary>현재 고개 각도(도, 양수면 아래).</summary>
        public float Pitch { get; private set; }

        /// <summary>캐릭터 모델이 떠 있는지(false 면 기본 도형).</summary>
        public bool HasCharacterModel => m_Rig != null;

        /// <summary>캐릭터를 바꾼다. 같은 캐릭터면 아무것도 하지 않는다.</summary>
        public void SetCharacter(int character)
        {
            if (!CharacterCatalog.IsValid(character) || character == m_Character)
            {
                return;
            }

            m_Character = character;
            m_Rig?.Dispose();
            CharacterProfile profile = CharacterCatalog.Get(character);
            m_Rig = CharacterRig.TryCreate(profile, m_Root.transform, profile.Height);
            RefreshVisibility();
        }

        /// <summary>내 캐릭터면 몸과 머리를 숨겨 시야를 가리지 않게 한다(손은 보인다).</summary>
        public void SetFirstPerson(bool firstPerson)
        {
            m_FirstPerson = firstPerson;
            RefreshVisibility();
        }

        /// <summary>3인칭 연출(피날레)에서 다시 전신을 보이게 한다.</summary>
        public void ShowFullBody() => SetFirstPerson(false);

        void RefreshVisibility()
        {
            bool primitives = m_Rig == null && !m_FirstPerson;
            RuntimeVisuals.SetVisible(m_Body, primitives);
            RuntimeVisuals.SetVisible(m_HeadRenderer, primitives);
            RuntimeVisuals.SetVisible(m_Nose, primitives);

            // 장갑 손: 1인칭에서는 카메라에 붙은 고무장갑 모델이 없을 때만, 3인칭에서는 캐릭터 모델이 없을 때만(모델은 자기 손이 있다)
            bool gloves = m_FirstPerson ? !FirstPersonHands.Active : m_Rig == null;
            RuntimeVisuals.SetVisible(m_LeftGlove, gloves);
            RuntimeVisuals.SetVisible(m_RightGlove, gloves);

            m_Rig?.SetFirstPerson(m_FirstPerson);
        }

        public void SetSeatColor(int seat)
        {
            RuntimeVisuals.SetColor(m_Body, s_SeatColors[Mathf.Clamp(seat, 0, s_SeatColors.Length - 1)]);
        }

        public static Color SeatColor(int seat) => s_SeatColors[Mathf.Clamp(seat, 0, s_SeatColors.Length - 1)];

        public void SetLook(float pitch)
        {
            Pitch = float.IsNaN(pitch) ? 0f : pitch;
            m_Head.localRotation = Quaternion.Euler(Pitch, 0f, 0f);
            if (m_Rig != null)
            {
                m_Rig.LookPitch = Pitch;
            }
        }

        /// <summary>손으로 찰싹 때리는 동작(양손 번갈아).</summary>
        public void PlayHit()
        {
            if (m_NextIsRight)
            {
                m_RightPunch = 1f;
            }
            else
            {
                m_LeftPunch = 1f;
            }

            m_NextIsRight = !m_NextIsRight;
            m_Rig?.Slap();
        }

        public void SetBaseAnim(CharacterAnim anim) => m_Rig?.SetBase(anim);

        public void PlayOnce(CharacterAnim anim) => m_Rig?.PlayOnce(anim);

        public void SetBaseExpression(Expression expression) => m_Rig?.SetBaseExpression(expression);

        public void ShowExpression(Expression expression, float seconds) => m_Rig?.ShowExpression(expression, seconds);

        /// <summary>Update 에서 호출.</summary>
        public void Tick(float deltaTime)
        {
            m_LeftPunch = Mathf.MoveTowards(m_LeftPunch, 0f, deltaTime * 8f);
            m_RightPunch = Mathf.MoveTowards(m_RightPunch, 0f, deltaTime * 8f);
            m_LeftHand.localPosition = m_LeftRest + new Vector3(0.12f, -0.05f, 0.35f) * Mathf.Sin(m_LeftPunch * Mathf.PI);
            m_RightHand.localPosition = m_RightRest + new Vector3(-0.12f, -0.05f, 0.35f) * Mathf.Sin(m_RightPunch * Mathf.PI);
            m_Rig?.Tick(deltaTime);
        }

        /// <summary>LateUpdate 에서 호출(애니메이션이 적용된 뒤 고개 각도를 더한다).</summary>
        public void LateTick() => m_Rig?.ApplyLook();

        public void Dispose()
        {
            m_Rig?.Dispose();
            m_Rig = null;
            if (m_Root != null)
            {
                UnityEngine.Object.Destroy(m_Root);
            }
        }
    }
}
