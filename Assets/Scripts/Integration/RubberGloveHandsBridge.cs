using KimchiBreaker.Presentation;
using UnityEngine;

/// <summary>
/// 남현 님의 1인칭 고무장갑 손(LocalRubberGloveHands)을 네트워크 게임(KimchiBreaker.Runtime)에 연결한다.
/// LocalRubberGloveHands 는 일반 스크립트 영역(Assembly-CSharp)에 있어 네트워크 쪽 어셈블리가 직접 부를 수 없으므로,
/// 게임 시작 전에 이 파일이 "때린 지점으로 장갑 휘두르기" 함수를 등록해 준다.
/// 타격 판정은 네트워크 쪽(서버 검증)이 하고, 이 연결은 손 동작(보이는 것)만 담당한다.
/// </summary>
static class RubberGloveHandsBridge
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    static void Register()
    {
        FirstPersonHands.SwingHandler = Swing;
    }

    static bool Swing(GameObject handsRoot, Vector3 worldTarget)
    {
        if (handsRoot == null)
        {
            return false;
        }

        var hands = handsRoot.GetComponentInChildren<LocalRubberGloveHands>();
        return hands != null && hands.PlaySwing(worldTarget, 1) >= 0;
    }
}
