using UnityEngine;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 남현 님이 만든 아트 에셋(모델/프리팹)을 네트워크 게임 화면에 연결하는 목록.
    /// 에셋은 원래 위치(Assets/3d_models, Assets/Prefabs)에 그대로 두고 여기서 참조만 한다.
    /// 값이 비어 있으면(에셋이 없거나 연결이 끊어지면) 각 화면은 기본 도형으로 대신한다.
    /// 에셋: Resources/KimchiBreaker/ArtCatalog.asset
    /// </summary>
    [CreateAssetMenu(menuName = "Kimchi Breaker/Art Catalog", fileName = "ArtCatalog")]
    public sealed class ArtCatalog : ScriptableObject
    {
        /// <summary>빨간 김장매트 모델(Assets/3d_models/KimjangMat.fbx).</summary>
        public GameObject KimjangMat;

        /// <summary>배추 모델(Assets/3d_models/NapaCabbage.fbx). 겉모습만 쓴다.</summary>
        public GameObject NapaCabbage;

        /// <summary>
        /// 투명 장독대 모델(Assets/3d_models/SkillJar/SkillJar.fbx).
        /// 프리팹 대신 모델을 직접 써서 방향을 모델 가져오기 설정 그대로 유지한다(똑바로 선 항아리).
        /// </summary>
        public GameObject SkillJar;

        /// <summary>장독대 유리 머티리얼(SkillJar.prefab 과 같은 순서: 바닥, 유리, 테두리, 안쪽 유리).</summary>
        public Material[] SkillJarMaterials;

        /// <summary>1인칭 고무장갑 손 프리팹(Assets/Prefabs/LocalRubberGloveHands.prefab). 카메라 아래에 붙인다.</summary>
        public GameObject FirstPersonHands;

        static ArtCatalog s_Loaded;
        static bool s_Tried;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Loaded = null;
            s_Tried = false;
        }

        /// <summary>목록을 불러온다. 없으면 null(호출 쪽은 기본 도형을 쓴다).</summary>
        public static ArtCatalog Instance
        {
            get
            {
                if (!s_Tried)
                {
                    s_Tried = true;
                    s_Loaded = Resources.Load<ArtCatalog>("KimchiBreaker/ArtCatalog");
                    if (s_Loaded == null)
                    {
                        Debug.LogWarning("[KimchiBreaker] Resources/KimchiBreaker/ArtCatalog.asset 이 없어 기본 도형으로 표시합니다.");
                    }
                }

                return s_Loaded;
            }
        }
    }
}
