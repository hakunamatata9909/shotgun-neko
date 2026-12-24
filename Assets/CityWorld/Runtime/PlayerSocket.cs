using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>
    /// B의 합성 지점이 플레이어 구현을 받는 자리. 임시 플레이어와 A의 실제 프리팹을 같은 방식으로 꽂는다.
    /// 월드 코드는 이 소켓이 내주는 계약 인터페이스만 사용한다.
    /// </summary>
    public abstract class PlayerSocket : MonoBehaviour
    {
        public abstract IPlayer Player { get; }
        public abstract ITraversalRules Rules { get; }
        /// <summary>월드와 진행 상태를 플레이어에 연결한다. 합성 지점이 한 번 호출한다.</summary>
        public abstract void Bind(IWorldTargets targets, IRunFlow flow);
        /// <summary>임시 HUD가 보여 줄 한 줄 상태. 계약에 없는 값이라 표시 전용이다.</summary>
        public virtual string StatusLine => "";
    }
}
