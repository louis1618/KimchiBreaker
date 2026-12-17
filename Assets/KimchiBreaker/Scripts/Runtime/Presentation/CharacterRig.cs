using System;
using System.Collections.Generic;
using KimchiBreaker.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace KimchiBreaker.Presentation
{
    /// <summary>캐릭터 동작. 이름은 모델의 애니메이션 이름과 같다.</summary>
    public enum CharacterAnim
    {
        Idle,
        Walk,
        Mix,
        Slap_L,
        Slap_R,
        Cheer,
        Surprised,
        Sneeze,
        HeadWhip,
    }

    /// <summary>
    /// 캐릭터 모델 하나(Resources/KimchiBreaker/Characters/&lt;id&gt;.fbx)를 띄우고 움직인다.
    /// - 애니메이션: PlayableGraph 로 9개 동작을 섞어 재생한다(Animator Controller 에셋이 필요 없다).
    /// - 고개: 애니메이션 위에 목/머리 뼈를 시선 각도만큼 더 돌린다.
    /// - 표정: 얼굴 재질의 텍스처 오프셋으로 4x2 표정 아틀라스의 칸을 고른다.
    /// 모델이나 동작이 빠져 있으면 <see cref="TryCreate"/> 가 null 을 돌려주고, 호출 쪽은 기본 도형을 쓴다.
    /// </summary>
    public sealed class CharacterRig : IDisposable
    {
        public const string ResourceFolder = "KimchiBreaker/Characters/";

        const float k_Fade = 0.12f;
        const float k_OneShotFade = 0.05f;

        static readonly int s_BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int s_MainTex = Shader.PropertyToID("_MainTex");
        static readonly int s_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int s_Color = Shader.PropertyToID("_Color");
        static readonly int s_Cull = Shader.PropertyToID("_Cull");
        static readonly int s_Smoothness = Shader.PropertyToID("_Smoothness");
        static readonly int s_Metallic = Shader.PropertyToID("_Metallic");
        static readonly string[] s_AnimNames = Enum.GetNames(typeof(CharacterAnim));
        static readonly Dictionary<string, Correction> s_Corrections = new Dictionary<string, Correction>();

        readonly GameObject m_Instance;
        readonly Renderer[] m_Renderers;
        readonly SkinnedMeshRenderer m_FaceRenderer;
        readonly int m_FaceMaterialIndex = -1;
        readonly List<Material> m_OwnedMaterials = new List<Material>();
        Material m_FaceMaterial;
        readonly Transform m_Neck;
        readonly Transform m_Head;
        readonly Transform m_ModelRoot;
        PlayableGraph m_Graph;
        readonly AnimationMixerPlayable m_Mixer;
        readonly AnimationClipPlayable[] m_Clips;
        readonly float[] m_Weights;
        readonly bool[] m_Loops;

        CharacterAnim m_Base = CharacterAnim.Idle;
        CharacterAnim m_Current = CharacterAnim.Idle;
        bool m_OneShotActive;
        float m_FadeSpeed = 1f / k_Fade;
        Expression m_BaseExpression = Expression.Neutral;
        Expression m_Expression = (Expression)255;
        float m_ExpressionHold;
        float m_BlinkTimer;
        bool m_SlapRight;

        struct Correction
        {
            public float Yaw;
            public float Scale;
            public float FootOffset;
        }

        public string Id { get; }

        /// <summary>방향/크기 보정이 들어간 캐릭터 최상위(이 아래에 모델이 있다). 레이어 지정, 위치 연출용.</summary>
        public Transform Root => m_ModelRoot;

        /// <summary>시선 각도(도, 양수면 아래). 애니메이션 위에 더해진다.</summary>
        public float LookPitch { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Corrections.Clear();

        /// <summary>
        /// 캐릭터를 만든다. 실패하면(모델/동작/뼈가 없으면) 경고를 남기고 null.
        /// </summary>
        public static CharacterRig TryCreate(CharacterProfile info, Transform parent, float targetHeight)
        {
            if (info == null || parent == null)
            {
                return null;
            }

            GameObject model = Resources.Load<GameObject>(ResourceFolder + info.Id);
            if (model == null)
            {
                Debug.LogWarning($"[KimchiBreaker] 캐릭터 모델이 없습니다: Resources/{ResourceFolder}{info.Id}.fbx (기본 도형으로 대신합니다)");
                return null;
            }

            var clips = new AnimationClip[s_AnimNames.Length];
            foreach (AnimationClip clip in Resources.LoadAll<AnimationClip>(ResourceFolder + info.Id))
            {
                if (clip == null || clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    continue;
                }

                // Blender 에서 내보낸 동작 이름은 "<캐릭터>|<동작>" 형태다.
                string name = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
                int index = Array.IndexOf(s_AnimNames, name);
                if (index >= 0)
                {
                    clips[index] = clip;
                }
            }

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null)
                {
                    Debug.LogWarning($"[KimchiBreaker] {info.Id}: '{s_AnimNames[i]}' 동작이 없습니다 (기본 도형으로 대신합니다)");
                    return null;
                }
            }

            try
            {
                return new CharacterRig(info, model, clips, parent, targetHeight);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return null;
            }
        }

        CharacterRig(CharacterProfile info, GameObject model, AnimationClip[] clips, Transform parent, float targetHeight)
        {
            Id = info.Id;

            // 방향/크기 보정을 위한 빈 부모 아래에 모델을 둔다.
            var root = new GameObject("Character_" + info.Id);
            m_ModelRoot = root.transform;
            m_ModelRoot.SetParent(parent, false);
            m_Instance = Object.Instantiate(model, m_ModelRoot, false);
            m_Instance.name = info.Id;

            m_Renderers = m_Instance.GetComponentsInChildren<Renderer>(true);
            Transform[] bones = m_Instance.GetComponentsInChildren<Transform>(true);
            m_Neck = Array.Find(bones, t => t.name == "neck");
            m_Head = Array.Find(bones, t => t.name == "head");

            // 재질은 FBX 가져오기 결과에 기대지 않고 원본(glTF) 설정대로 직접 만든다.
            // 몸 = 몸 텍스처, 얼굴 = 표정 아틀라스, 포인트 = 몸 텍스처 x 캐릭터 대표색, 모두 양면.
            Texture2D bodyTexture = Resources.Load<Texture2D>(ResourceFolder + info.Id + "_body");
            Texture2D faceTexture = Resources.Load<Texture2D>(ResourceFolder + info.Id + "_face");
            if (bodyTexture == null || faceTexture == null)
            {
                Debug.LogWarning($"[KimchiBreaker] {info.Id}: 텍스처(_body/_face)를 찾지 못했습니다. 색 없이 표시됩니다.");
            }

            var accent = new Color(((info.AccentRgb >> 16) & 0xFF) / 255f, ((info.AccentRgb >> 8) & 0xFF) / 255f, (info.AccentRgb & 0xFF) / 255f, 1f);
            foreach (SkinnedMeshRenderer skinned in m_Instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skinned.updateWhenOffscreen = true; // 고개를 크게 돌려도 화면 밖 판정으로 사라지지 않게
                Material[] materials = skinned.sharedMaterials;
                var instances = new Material[materials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    string name = materials[i] != null ? materials[i].name : string.Empty;
                    bool isFace = name.EndsWith("_Face", StringComparison.Ordinal);
                    bool isAccent = name.EndsWith("_Accent", StringComparison.Ordinal);
                    instances[i] = CreateMaterial(materials[i], isFace ? faceTexture : bodyTexture, isAccent ? accent : Color.white);
                    if (isFace)
                    {
                        m_FaceRenderer = skinned;
                        m_FaceMaterialIndex = i;
                        m_FaceMaterial = instances[i];
                    }
                }

                skinned.sharedMaterials = instances;
            }

            ApplyCorrection(info, targetHeight);

            var animator = m_Instance.GetComponent<Animator>();
            if (animator == null)
            {
                animator = m_Instance.AddComponent<Animator>();
            }

            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            m_Graph = PlayableGraph.Create("Character_" + info.Id);
            m_Graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(m_Graph, "Animation", animator);
            m_Mixer = AnimationMixerPlayable.Create(m_Graph, clips.Length);
            output.SetSourcePlayable(m_Mixer);

            m_Clips = new AnimationClipPlayable[clips.Length];
            m_Weights = new float[clips.Length];
            m_Loops = new bool[clips.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                m_Clips[i] = AnimationClipPlayable.Create(m_Graph, clips[i]);
                m_Clips[i].SetApplyFootIK(false);
                m_Graph.Connect(m_Clips[i], 0, m_Mixer, i);
                var anim = (CharacterAnim)i;
                m_Loops[i] = anim == CharacterAnim.Idle || anim == CharacterAnim.Walk || anim == CharacterAnim.Mix ||
                             anim == CharacterAnim.Cheer || anim == CharacterAnim.HeadWhip;
            }

            m_Weights[(int)CharacterAnim.Idle] = 1f;
            ApplyWeights();
            m_Graph.Play();

            m_BlinkTimer = UnityEngine.Random.Range(1f, 4f);
            SetExpressionImmediate(Expression.Neutral);
        }

        /// <summary>
        /// 모델이 +Z 를 보고, 키가 <paramref name="targetHeight"/> 가 되고, 발이 바닥(y=0)에 닿도록 맞춘다.
        /// 변환 과정의 축/단위 차이가 있어도 화면이 틀어지지 않게 하는 안전장치다(캐릭터별로 한 번만 계산).
        /// </summary>
        void ApplyCorrection(CharacterProfile info, float targetHeight)
        {
            if (!s_Corrections.TryGetValue(info.Id, out Correction correction))
            {
                correction = MeasureCorrection(targetHeight);
                s_Corrections[info.Id] = correction;
            }

            m_ModelRoot.localRotation = Quaternion.Euler(0f, correction.Yaw, 0f);
            m_ModelRoot.localScale = Vector3.one * correction.Scale;
            m_ModelRoot.localPosition = new Vector3(0f, correction.FootOffset, 0f);
        }

        Correction MeasureCorrection(float targetHeight)
        {
            var result = new Correction { Yaw = 0f, Scale = 1f, FootOffset = 0f };
            Bounds bounds = default;
            bool hasBounds = false;
            Vector3 faceSum = Vector3.zero;
            int faceCount = 0;

            // 아직 보정 전(회전 0, 크기 1)인 상태의 기본 자세 정점으로 측정한다.
            foreach (SkinnedMeshRenderer skinned in m_Instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var baked = new Mesh();
                try
                {
                    skinned.BakeMesh(baked, false);
                    Vector3[] vertices = baked.vertices;
                    var local = new Vector3[vertices.Length];
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        local[i] = m_ModelRoot.InverseTransformPoint(skinned.transform.TransformPoint(vertices[i]));
                        if (!hasBounds)
                        {
                            bounds = new Bounds(local[i], Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            bounds.Encapsulate(local[i]);
                        }
                    }

                    if (skinned == m_FaceRenderer && m_FaceMaterialIndex < baked.subMeshCount)
                    {
                        foreach (int index in baked.GetIndices(m_FaceMaterialIndex))
                        {
                            faceSum += local[index];
                            faceCount++;
                        }
                    }
                }
                finally
                {
                    Object.Destroy(baked);
                }
            }

            if (!hasBounds || bounds.size.y < 0.01f)
            {
                return result;
            }

            // 원작 비율을 유지한다. 단위 변환 실수처럼 크게 어긋난 경우(예: 100배)에만 키를 맞춘다.
            float ratio = targetHeight / bounds.size.y;
            result.Scale = ratio > 0.7f && ratio < 1.4f ? 1f : Mathf.Clamp(ratio, 0.01f, 100f);
            result.FootOffset = -bounds.min.y * result.Scale;
            if (faceCount > 0)
            {
                Vector3 face = faceSum / faceCount - new Vector3(bounds.center.x, 0f, bounds.center.z);
                if (new Vector2(face.x, face.z).sqrMagnitude > 0.0001f)
                {
                    result.Yaw = -Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
                }
            }

            return result;
        }

        // ------------------------------------------------------------------ 표시

        /// <summary>1인칭(내 캐릭터)이면 모델은 그림자만 남기고 보이지 않게 한다.</summary>
        public void SetFirstPerson(bool firstPerson)
        {
            foreach (Renderer renderer in m_Renderers)
            {
                if (renderer != null)
                {
                    renderer.shadowCastingMode = firstPerson ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                }
            }
        }

        public void SetVisible(bool visible)
        {
            if (m_ModelRoot != null)
            {
                m_ModelRoot.gameObject.SetActive(visible);
            }
        }

        // ------------------------------------------------------------------ 동작

        /// <summary>계속 반복할 기본 동작(대기/걷기/환호 등).</summary>
        public void SetBase(CharacterAnim anim)
        {
            m_Base = anim;
            if (!m_OneShotActive && m_Current != anim)
            {
                CrossFade(anim, k_Fade);
            }
        }

        /// <summary>한 번 재생하고 기본 동작으로 돌아가는 동작(때리기, 재채기 등).</summary>
        public void PlayOnce(CharacterAnim anim)
        {
            m_OneShotActive = true;
            CrossFade(anim, k_OneShotFade);
        }

        /// <summary>양손 번갈아 때리기.</summary>
        public void Slap()
        {
            m_SlapRight = !m_SlapRight;
            PlayOnce(m_SlapRight ? CharacterAnim.Slap_R : CharacterAnim.Slap_L);
            if (m_BaseExpression == Expression.Neutral)
            {
                ShowExpression(Expression.Focus, 0.5f);
            }
        }

        void CrossFade(CharacterAnim anim, float fade)
        {
            m_Current = anim;
            m_FadeSpeed = 1f / Mathf.Max(0.01f, fade);
            if (m_Graph.IsValid())
            {
                m_Clips[(int)anim].SetTime(0.0);
            }
        }

        // ------------------------------------------------------------------ 표정

        /// <summary>기본 표정(상황에 따라 계속 유지되는 표정).</summary>
        public void SetBaseExpression(Expression expression)
        {
            m_BaseExpression = expression;
            if (m_ExpressionHold <= 0f)
            {
                SetExpressionImmediate(expression);
            }
        }

        /// <summary>잠깐 보여 줄 표정. <paramref name="seconds"/> 뒤 기본 표정으로 돌아간다.</summary>
        public void ShowExpression(Expression expression, float seconds)
        {
            m_ExpressionHold = Mathf.Max(0.05f, seconds);
            SetExpressionImmediate(expression);
        }

        /// <summary>원본 재질의 셰이더(없거나 텍스처를 못 받으면 URP Lit)로 새 재질을 만든다.</summary>
        Material CreateMaterial(Material source, Texture texture, Color color)
        {
            Material material;
            if (source != null && (source.HasProperty(s_BaseMap) || source.HasProperty(s_MainTex)))
            {
                material = new Material(source);
            }
            else
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                material = lit != null ? new Material(lit) : new Material(source != null ? source.shader : Shader.Find("Standard"));
            }

            material.name = (source != null ? source.name : "Character") + " (runtime)";
            if (texture != null)
            {
                if (material.HasProperty(s_BaseMap))
                {
                    material.SetTexture(s_BaseMap, texture);
                }

                if (material.HasProperty(s_MainTex))
                {
                    material.SetTexture(s_MainTex, texture);
                }
            }

            if (material.HasProperty(s_BaseColor))
            {
                material.SetColor(s_BaseColor, color);
            }

            if (material.HasProperty(s_Color))
            {
                material.SetColor(s_Color, color);
            }

            if (material.HasProperty(s_Cull))
            {
                material.SetFloat(s_Cull, (float)CullMode.Off); // 원본이 양면 재질
            }

            if (material.HasProperty(s_Metallic))
            {
                material.SetFloat(s_Metallic, 0f);
            }

            if (material.HasProperty(s_Smoothness))
            {
                material.SetFloat(s_Smoothness, 0.15f); // 원본은 반사광 없음
            }

            m_OwnedMaterials.Add(material);
            return material;
        }

        void SetExpressionImmediate(Expression expression)
        {
            if (expression == m_Expression || m_FaceMaterial == null)
            {
                return;
            }

            m_Expression = expression;
            int cell = Mathf.Clamp((int)expression, 0, CharacterCatalog.ExpressionColumns * CharacterCatalog.ExpressionRows - 1);
            float column = cell % CharacterCatalog.ExpressionColumns;
            float row = cell / CharacterCatalog.ExpressionColumns;

            // 얼굴 UV 는 아틀라스 왼쪽 위 칸(기본 표정)에 맞춰져 있다. 오프셋으로 다른 칸을 가리킨다.
            var scaleOffset = new Vector4(1f, 1f, column / CharacterCatalog.ExpressionColumns, -row / CharacterCatalog.ExpressionRows);
            var offset = new Vector2(scaleOffset.z, scaleOffset.w);
            if (m_FaceMaterial.HasProperty(s_BaseMap))
            {
                m_FaceMaterial.SetTextureOffset(s_BaseMap, offset);
            }

            if (m_FaceMaterial.HasProperty(s_MainTex))
            {
                m_FaceMaterial.SetTextureOffset(s_MainTex, offset);
            }
        }

        // ------------------------------------------------------------------ 매 프레임

        /// <summary>동작 전환/반복/표정 타이머 처리. Update 에서 호출한다.</summary>
        public void Tick(float deltaTime)
        {
            if (!m_Graph.IsValid())
            {
                return;
            }

            int current = (int)m_Current;
            AnimationClipPlayable playable = m_Clips[current];
            double length = Math.Max(0.01, playable.GetAnimationClip().length);
            double time = playable.GetTime();
            if (m_Loops[current])
            {
                if (time >= length)
                {
                    playable.SetTime(time % length);
                }
            }
            else if (time >= length)
            {
                playable.SetTime(length); // 마지막 자세에서 멈춤
                if (m_OneShotActive)
                {
                    m_OneShotActive = false;
                    CrossFade(m_Base, k_Fade);
                }
            }

            float step = deltaTime * m_FadeSpeed;
            for (int i = 0; i < m_Weights.Length; i++)
            {
                m_Weights[i] = Mathf.MoveTowards(m_Weights[i], i == (int)m_Current ? 1f : 0f, step);
            }

            ApplyWeights();

            if (m_ExpressionHold > 0f)
            {
                m_ExpressionHold -= deltaTime;
                if (m_ExpressionHold <= 0f)
                {
                    SetExpressionImmediate(m_BaseExpression);
                }
            }

            m_BlinkTimer -= deltaTime;
            if (m_BlinkTimer <= 0f)
            {
                m_BlinkTimer = UnityEngine.Random.Range(1.8f, 4.5f);
                if (m_ExpressionHold <= 0f && m_BaseExpression == Expression.Neutral)
                {
                    ShowExpression(Expression.Blink, 0.12f);
                }
            }
        }

        /// <summary>애니메이션 위에 시선(고개 숙임)을 더한다. LateUpdate 에서 호출한다.</summary>
        public void ApplyLook()
        {
            if (m_ModelRoot == null)
            {
                return;
            }

            float pitch = Mathf.Clamp(float.IsNaN(LookPitch) ? 0f : LookPitch, -60f, 60f);
            Vector3 axis = m_ModelRoot.parent != null ? m_ModelRoot.parent.right : Vector3.right;
            if (m_Neck != null)
            {
                m_Neck.rotation = Quaternion.AngleAxis(pitch * 0.4f, axis) * m_Neck.rotation;
            }

            if (m_Head != null)
            {
                m_Head.rotation = Quaternion.AngleAxis(pitch * 0.6f, axis) * m_Head.rotation;
            }
        }

        void ApplyWeights()
        {
            float total = 0f;
            for (int i = 0; i < m_Weights.Length; i++)
            {
                total += m_Weights[i];
            }

            for (int i = 0; i < m_Weights.Length; i++)
            {
                m_Mixer.SetInputWeight(i, total > 0.0001f ? m_Weights[i] / total : (i == (int)m_Current ? 1f : 0f));
            }
        }

        public void Dispose()
        {
            if (m_Graph.IsValid())
            {
                m_Graph.Destroy();
            }

            if (m_ModelRoot != null)
            {
                Object.Destroy(m_ModelRoot.gameObject);
            }

            foreach (Material material in m_OwnedMaterials)
            {
                if (material != null)
                {
                    Object.Destroy(material);
                }
            }

            m_OwnedMaterials.Clear();
        }
    }
}
