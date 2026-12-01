using System.Collections.Generic;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 염소(Goatz)의 뿔 쳐올리기 공격 이펙트를 재생한다.
    /// Goatz_GoreAttack 클립의 애니메이션 이벤트가 <see cref="PlayHornSlash"/>, <see cref="PlayHornImpact"/>를 부르므로
    /// 이펙트가 모션과 항상 같은 시점에 나온다. Animator와 같은 오브젝트(염소 루트)에 붙인다.
    ///   쳐올리기: 뿔 끝 궤적(턱 아래 → 얼굴 앞 → 머리 위)을 따라 그려지는 긁힘.
    ///             재생 직후 머리 뒤쪽 위로 조각이 잠깐 튀므로 앞부분을 건너뛰고 재생한다.
    ///   타격: 뿔이 앞을 지나는 지점에서 터지는 타격.
    /// </summary>
    public class GoatzGoreAttackVfx : MonoBehaviour
    {
        [Header("Effects")]
        [Tooltip("뿔 끝 궤적을 따라 그려지는 긁힘. 염소 자식으로 두고 위치·각도·크기를 맞춘다")]
        [SerializeField] private GameObject _hornSlash;
        [Tooltip("쳐올리기 재생 시 건너뛰는 앞부분(초). 시작 직후 뒤쪽 위로 튀는 조각을 가린다")]
        [SerializeField, Min(0f)] private float _hornSlashSkip = 0.025f;
        [Tooltip("뿔이 앞을 지나는 지점의 타격")]
        [SerializeField] private GameObject _hornImpact;

        private ParticleSystem[] _hornSlashRoots;
        private ParticleSystem[] _hornImpactRoots;

        private void Awake()
        {
            _hornSlashRoots = FindRootSystems(_hornSlash);
            _hornImpactRoots = FindRootSystems(_hornImpact);
        }

        private void OnDisable()
        {
            Stop(_hornSlashRoots);
            Stop(_hornImpactRoots);
        }

        // 애니메이션 이벤트: 뿔을 쳐올리기 시작할 때
        public void PlayHornSlash()
        {
            Play(_hornSlashRoots, _hornSlashSkip);
        }

        // 애니메이션 이벤트: 뿔이 앞을 지날 때
        public void PlayHornImpact()
        {
            Play(_hornImpactRoots, 0f);
        }

        private static void Play(ParticleSystem[] roots, float skip)
        {
            if (roots == null)
                return;

            foreach (ParticleSystem system in roots)
            {
                if (system == null)
                    continue;

                // 처음부터 다시 재생한다. 건너뛸 시간이 있으면 그만큼 미리 진행시킨 뒤 이어서 재생한다
                system.Simulate(skip, true, true, true);
                system.Play(true);
            }
        }

        private static void Stop(ParticleSystem[] roots)
        {
            if (roots == null)
                return;

            foreach (ParticleSystem system in roots)
            {
                if (system != null)
                    system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        // 이펙트 안에서 위쪽에 다른 파티클 시스템이 없는 시스템들 (이들을 재생하면 자식까지 함께 재생된다)
        private static ParticleSystem[] FindRootSystems(GameObject effect)
        {
            if (effect == null)
                return null;

            var roots = new List<ParticleSystem>();

            foreach (ParticleSystem system in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!HasSystemAbove(system.transform, effect.transform))
                    roots.Add(system);
            }

            return roots.ToArray();
        }

        // effectRoot까지 올라가는 동안 부모 중에 파티클 시스템이 있는지
        private static bool HasSystemAbove(Transform child, Transform effectRoot)
        {
            if (child == effectRoot)
                return false;

            for (Transform parent = child.parent; parent != null; parent = parent.parent)
            {
                if (parent.GetComponent<ParticleSystem>() != null)
                    return true;

                if (parent == effectRoot)
                    return false;
            }

            return false;
        }
    }
}
