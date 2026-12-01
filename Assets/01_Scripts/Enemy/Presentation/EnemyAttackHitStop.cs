using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 적 공격이 플레이어(A·B)에게 실제로 피해를 준 순간 히트스톱을 건다. 씬에 하나 둔다.
    /// 플레이어 쪽 피격 이벤트(PlayerAHurtbox·PlayerBHurtbox.Damaged)를 구독만 하므로 플레이어 코드는 건드리지 않는다.
    /// 회피·피격 무적으로 막힌 공격에는 이벤트가 오지 않아 히트스톱도 없다.
    /// 길이는 피해량 구간으로 정하고, 콤보 마지막 타(<see cref="EnemyComboFinisher"/>)는 피해량과 관계없이 정한 길이를 쓴다.
    /// 시간 배율은 게임필의 시간 요청으로 넣으므로, 플레이어 피격 연출의 짧은 히트스톱과 겹치면 더 긴 쪽이 남는다.
    /// </summary>
    public class EnemyAttackHitStop : MonoBehaviour
    {
        [Serializable]
        private struct Tier
        {
            [Tooltip("이 피해량 이상이면 이 구간을 쓴다")]
            [Min(0f)] public float MinDamage;
            [Tooltip("히트스톱 길이(실제 시간, 초)")]
            [Min(0f)] public float Duration;
        }

        [Tooltip("피해량 구간. 피해량 이상인 구간 중 MinDamage가 가장 큰 것을 쓴다")]
        [SerializeField]
        private Tier[] _tiers =
        {
            new Tier { MinDamage = 0f, Duration = 0.2f },
            new Tier { MinDamage = 20f, Duration = 0.3f },
            new Tier { MinDamage = 50f, Duration = 0.4f },
            new Tier { MinDamage = 75f, Duration = 0.5f }
        };

        [Tooltip("콤보 마지막 타의 히트스톱 길이. 피해량과 관계없이 이 값을 쓴다")]
        [SerializeField, Min(0f)] private float _comboFinisherDuration = 0.5f;

        [Tooltip("히트스톱 중 시간 배율 (0이면 완전히 멈춘다)")]
        [SerializeField, Range(0f, 1f)] private float _timeScale;
        [Tooltip("끝날 때 배율이 1로 돌아오는 시간(실제 시간, 초)")]
        [SerializeField, Min(0f)] private float _blendOut = 0.02f;
        [Tooltip("게임필 시간 요청의 우선순위. 플레이어 피격 연출(5)과 같게 두면 둘 중 긴 쪽이 남는다")]
        [SerializeField] private int _priority = 5;
        [SerializeField] private bool _log;

        private PlayerAHurtbox[] _hurtboxesA = Array.Empty<PlayerAHurtbox>();
        private PlayerBHurtbox[] _hurtboxesB = Array.Empty<PlayerBHurtbox>();

        // 시작 때 꺼져 있는 교체 캐릭터도 찾아 구독한다
        private void Start()
        {
            _hurtboxesA = FindObjectsByType<PlayerAHurtbox>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _hurtboxesB = FindObjectsByType<PlayerBHurtbox>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (PlayerAHurtbox hurtbox in _hurtboxesA)
                hurtbox.Damaged += OnPlayerDamaged;

            foreach (PlayerBHurtbox hurtbox in _hurtboxesB)
                hurtbox.Damaged += OnPlayerDamaged;
        }

        private void OnDestroy()
        {
            foreach (PlayerAHurtbox hurtbox in _hurtboxesA)
            {
                if (hurtbox != null)
                    hurtbox.Damaged -= OnPlayerDamaged;
            }

            foreach (PlayerBHurtbox hurtbox in _hurtboxesB)
            {
                if (hurtbox != null)
                    hurtbox.Damaged -= OnPlayerDamaged;
            }
        }

        // 피해를 준 판정과 같은 호출 안에서 불리므로, 콤보 마지막 타 표시가 켜져 있으면 그 타의 피해다
        private void OnPlayerDamaged(DamageInfo info)
        {
            bool finisher = EnemyComboFinisher.IsActive;
            float duration = finisher ? _comboFinisherDuration : GetDuration(info.Amount);

            if (_log)
                Debug.Log($"[EnemyAttackHitStop] 피해 {info.Amount:0.#}{(finisher ? " (콤보 마지막 타)" : "")} → 히트스톱 {duration:0.##}초", this);

            GameFeelRunner runner = GameFeelRunner.Instance;

            if (!GameFeel.Enabled || runner == null || duration <= 0f)
                return;

            runner.PlayTime(_timeScale, duration, _blendOut, _priority);
        }

        private float GetDuration(float damage)
        {
            float duration = 0f;
            float bestMin = float.NegativeInfinity;

            foreach (Tier tier in _tiers)
            {
                if (damage >= tier.MinDamage && tier.MinDamage > bestMin)
                {
                    bestMin = tier.MinDamage;
                    duration = tier.Duration;
                }
            }

            return duration;
        }
    }
}
