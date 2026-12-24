using UnityEngine;

namespace ShotgunNeko.ArtStudies
{
    public sealed class RopeSign : MonoBehaviour
    {
        [SerializeField] Transform ropeAnchor;
        [SerializeField] BoxCollider targetCollider;

        public Transform RopeAnchor => ropeAnchor;
        public BoxCollider TargetCollider => targetCollider;
    }
}
