using KimchiBreaker.Core;
using KimchiBreaker.Net;
using UnityEngine;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 추첨 단계에 김장포대 가운데에 나타나는 NPC '김치전사'.
    /// 당첨 결과는 이미 모든 피어에 동기화되어 있으므로 각 PC 가 같은 연출을 따로 재생한다(네트워크 오브젝트가 아님).
    /// 장독대에서 김치를 꺼내는 정식 연출은 남현 님 담당이라, 등장/퇴장과 기본 동작만 맡는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LotteryWarrior : MonoBehaviour
    {
        /// <summary>추첨 시간 중 이 비율이 지나면 당첨을 발표한다(환호).</summary>
        public const float RevealFraction = 0.55f;

        CharacterRig m_Rig;
        bool m_Tried;

        public static LotteryWarrior Create()
        {
            var go = new GameObject("LotteryWarrior");
            return go.AddComponent<LotteryWarrior>();
        }

        void Update()
        {
            MatchNetwork match = MatchNetwork.Instance;
            bool show = match != null && match.IsSpawned && match.Snapshot.Phase == MatchPhase.Lottery;
            if (!show)
            {
                m_Rig?.SetVisible(false);
                return;
            }

            if (m_Rig == null)
            {
                if (m_Tried)
                {
                    return; // 모델이 없으면 다시 시도하지 않는다(경고는 한 번만)
                }

                m_Tried = true;
                m_Rig = CharacterRig.TryCreate(CharacterCatalog.Warrior, transform, CharacterCatalog.Warrior.Height);
                if (m_Rig == null)
                {
                    return;
                }
            }

            m_Rig.SetVisible(true);
            MatchSnapshot snapshot = match.Snapshot;
            double duration = snapshot.HasDeadline ? snapshot.PhaseEndTime - snapshot.PhaseStartTime : 0.0;
            double elapsed = match.ServerNow - snapshot.PhaseStartTime;
            bool revealed = duration <= 0.0 || elapsed >= duration * RevealFraction;
            bool hasWinner = snapshot.WinningTicket > 0;

            m_Rig.SetBase(revealed && hasWinner ? CharacterAnim.Cheer : CharacterAnim.Mix);
            m_Rig.SetBaseExpression(revealed ? (hasWinner ? Expression.Excited : Expression.Surprised) : Expression.Focus);

            // 포대 가운데에서 천천히 돌며 모두를 한 번씩 바라본다.
            transform.SetPositionAndRotation(new Vector3(0f, 0.05f, 0f), Quaternion.Euler(0f, (float)(elapsed * 40.0), 0f));
            m_Rig.Tick(Time.deltaTime);
        }

        void LateUpdate()
        {
            m_Rig?.ApplyLook();
        }

        void OnDestroy()
        {
            m_Rig?.Dispose();
            m_Rig = null;
        }
    }
}
