using System;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>한 스테이지(1웨이브)의 생존 시간, 보상 시각, 적 구성과 등장 속도.</summary>
    [Serializable]
    public sealed class WaveSpec
    {
        public string label;
        [Tooltip("이 스테이지에 번갈아 등장하는 일반 적 프리팹")]
        public GameObject[] machines = Array.Empty<GameObject>();
        [Tooltip("일반 적 프리팹 순서별 등장 허용 시점(웨이브 시작 후 초). 비어 있는 항목은 처음부터 등장")]
        public float[] machineUnlockSeconds = Array.Empty<float>();
        [Tooltip("남은 시간이 bossLeadSeconds에 도달하면 나타나는 보스")]
        public GameObject boss;
        [Min(1f)] public float durationSeconds = 60f;
        [Min(0f)] public float midRewardSeconds = 20f;
        [Min(0f)] public float bossLeadSeconds = 15f;
        [Min(0)] public int maxAlive;
        [Min(0f)] public float spawnInterval;
        [Min(0f)] public float bossHealthScale = 1f;
    }

    /// <summary>
    /// B08. 스테이지별 웨이브 데이터. 코드 수정 없이 인스펙터에서 적 구성과 난이도를 조정한다.
    /// 표보다 뒤 스테이지는 마지막 줄을 그대로 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "Shotgun Neko/Wave Table", fileName = "Stage Waves")]
    public sealed class WaveTable : ScriptableObject
    {
        [SerializeField] WaveSpec[] stages = Array.Empty<WaveSpec>();

        public int Count => stages.Length;
        public WaveSpec For(int stage) => stages.Length == 0 ? null : stages[Mathf.Clamp(stage - 1, 0, stages.Length - 1)];
        public void Replace(WaveSpec[] specs) => stages = specs ?? Array.Empty<WaveSpec>();
    }
}
