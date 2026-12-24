using System;
using System.Collections.Generic;
using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>등록소가 전투 대상에게 피격·처형 결과를 묻는 B 내부 연결점.</summary>
    public interface ITargetBody
    {
        Vector3 Anchor { get; }
        bool Boss { get; }
        HitResult TakeShotgunHit(int damage);
        HitResult TakeFireworkHit(int damage);
        /// <summary>이번 호출로 사망했으면 true.</summary>
        bool Execute();
        void Stagger(float duration);
    }

    /// <summary>
    /// B03. 적의 콜라이더를 개체 ID로 묶고 수명을 관리한다.
    /// ID는 실행 세션 동안 증가만 하므로 죽음·디스폰·풀 재사용 뒤 옛 ID는 항상 조회 실패한다.
    /// </summary>
    public sealed class TargetRegistry : IWorldTargets
    {
        sealed class Entry
        {
            public int id;
            public TargetKind kind;
            public Collider[] colliders;
            public ITargetBody body;
        }

        readonly Dictionary<int, Entry> live = new();
        readonly Dictionary<Collider, int> byCollider = new();
        readonly RaycastHit[] sight = new RaycastHit[32];
        readonly List<int> nearby = new(32);
        bool bursting;
        int nextId;

        /// <summary>진행 상태가 Combat일 때만 true. 합성 지점이 연결한다.</summary>
        public Func<bool> InCombat = () => true;
        /// <summary>A의 ITraversalRules.ExecutionReach. 합성 지점이 연결한다.</summary>
        public Func<float> ExecutionReach = () => 0f;
        internal Transform PlayerRoot { get; set; }

        public int Count => live.Count;
        public int CountOf(TargetKind kind)
        {
            int n = 0;
            foreach (var entry in live.Values) if (entry.kind == kind) n++;
            return n;
        }
        public bool IsLive(int id) => live.ContainsKey(id);
        public IEnumerable<int> IdsOf(TargetKind kind)
        {
            foreach (var entry in live.Values) if (entry.kind == kind) yield return entry.id;
        }

        public int RegisterBody(ITargetBody body, Collider[] colliders)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));
            return Add(new Entry { kind = body.Boss ? TargetKind.Boss : TargetKind.Machine, body = body, colliders = colliders });
        }

        int Add(Entry entry)
        {
            entry.id = ++nextId;
            entry.colliders ??= Array.Empty<Collider>();
            live.Add(entry.id, entry);
            // 자식 콜라이더가 여러 개여도 모두 같은 개체 ID를 가리킨다.
            foreach (var collider in entry.colliders)
                if (collider) byCollider[collider] = entry.id;
            return entry.id;
        }

        public bool Unregister(int id)
        {
            if (!live.TryGetValue(id, out var entry)) return false;
            live.Remove(id);
            foreach (var collider in entry.colliders)
                if (collider is not null && byCollider.TryGetValue(collider, out int owner) && owner == id) byCollider.Remove(collider);
            return true;
        }

        public void Clear()
        {
            live.Clear();
            byCollider.Clear();
        }

        public bool TryGetTargetId(Collider hitCollider, out int targetId)
        {
            targetId = default;
            if (!hitCollider || !hitCollider.enabled || !hitCollider.gameObject.activeInHierarchy) return false;
            if (!byCollider.TryGetValue(hitCollider, out int id) || !live.ContainsKey(id)) return false;
            targetId = id;
            return true;
        }

        public bool TryGetRopeTarget(int targetId, out RopeTarget target)
        {
            target = default;
            if (!live.TryGetValue(targetId, out var entry)) return false;
            target = new RopeTarget(targetId, entry.kind, entry.body.Anchor);
            return true;
        }

        public HitResult ApplyShotgunHit(int targetId, int damage)
        {
            if (damage <= 0 || !InCombat() || !live.TryGetValue(targetId, out var entry))
                return HitResult.Rejected;
            return entry.body.TakeShotgunHit(damage);
        }

        public ExecutionResult TryExecute(int targetId, Vector3 ropeOrigin)
        {
            if (!InCombat() || !live.TryGetValue(targetId, out var entry))
                return ExecutionResult.Rejected;
            Vector3 gap = entry.body.Anchor - ropeOrigin;
            float distance = gap.magnitude;
            if (distance > ExecutionReach()) return ExecutionResult.Rejected;
            if (distance > .001f)
            {
                Physics.SyncTransforms();
                if (Blocked(ropeOrigin, gap / distance, distance, targetId)) return ExecutionResult.Rejected;
            }
            if (entry.kind == TargetKind.Boss) return ExecutionResult.Immune;
            return entry.body.Execute() ? ExecutionResult.Executed : ExecutionResult.Rejected;
        }

        public void StaggerMachines(Vector3 origin, float radius, float duration)
        {
            if (!InCombat() || radius <= 0f || duration <= 0f) return;
            Physics.SyncTransforms();
            foreach (var entry in live.Values)
            {
                if (entry.kind == TargetKind.Machine && BlastReaches(origin, entry.body.Anchor, radius, entry.id))
                    entry.body.Stagger(duration);
            }
        }

        public int BurstFireworks(ReadOnlySpan<int> directHits, float radius, int damage)
        {
            if (bursting || !InCombat() || directHits.IsEmpty || radius <= 0 || damage <= 0 ||
                !live.TryGetValue(directHits[0], out var source) || source.body == null) return 0;
            int count = 0;
            bursting = true;
            try
            {
                Physics.SyncTransforms();
                Vector3 origin = source.body.Anchor;
                foreach (var entry in live.Values)
                {
                    if (entry.kind != TargetKind.Machine || directHits.IndexOf(entry.id)>=0) continue;
                    if (BlastReaches(origin,entry.body.Anchor,radius,entry.id)) nearby.Add(entry.id);
                }
                // Each defeated machine unregisters itself synchronously. The
                // snapshot contains session IDs and cannot hit a recycled body.
                for (int i=0; i<nearby.Count && InCombat(); ++i)
                {
                    if (live.TryGetValue(nearby[i],out var entry) &&
                        entry.body.TakeFireworkHit(damage)!=HitResult.Rejected) count++;
                }
            }
            finally
            {
                nearby.Clear();
                bursting=false;
            }
            return count;
        }

        internal bool BlastReaches(Vector3 origin, Vector3 target, float radius, int targetId)
        {
            Vector3 offset = target - origin;
            if (Mathf.Abs(offset.y) > 2.25f || offset.x * offset.x + offset.z * offset.z > radius * radius)
                return false;
            Vector3 rayOrigin = origin + Vector3.up * .25f;
            Vector3 ray = target - rayOrigin;
            float distance = ray.magnitude;
            return distance <= .001f || !Blocked(rayOrigin, ray / distance, distance, targetId, blast: true);
        }

        bool Blocked(Vector3 origin, Vector3 direction, float distance, int targetId, bool blast = false)
        {
            var hits = sight;
            int count = Physics.RaycastNonAlloc(origin, direction, hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(origin, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (blast && PlayerRoot && collider.transform.IsChildOf(PlayerRoot)) continue;
                if (byCollider.TryGetValue(collider, out int owner) &&
                    (owner == targetId || (blast && live.TryGetValue(owner, out var blocker) && blocker.body != null)))
                    continue;
                return true;
            }
            return false;
        }
    }
}
