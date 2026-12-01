using System;
using UnityEngine;
using UnityEngine.Video;

namespace UI
{
    // B(검사)의 상태를 읽어 HUD 초상 영상을 고른다. 재생과 크로스페이드는 CharacterProfileVideoView가 한다.
    // PlayerAProfileVideoBinder와 같은 규칙: 게임 규칙은 건드리지 않고 이벤트만 구독한다.
    //   바탕(계속 반복): 평소 Idle / 체력이 낮으면 LowHp / 사망하면 Dead(마지막 장면에서 멈춤)
    //   반응(한 번 재생하고 바탕으로 복귀): 피격, 회복·부활, 회피, 극한 회피, 공격, 스킬, 궁극기, 교체 등장
    //   반응이 겹치면 우선순위가 높은 쪽이 이긴다. 같은 우선순위는 바로 갈아타고, 낮은 쪽은 무시한다.
    public class PlayerBProfileVideoBinder : MonoBehaviour
    {
        // 숫자가 클수록 우선한다
        private enum Reaction
        {
            None = 0,
            Soft = 1,
            Attack = 2,
            Skill = 3,
            Perfect = 4,
            Hit = 5,
        }

        // 한 번 재생하는 영상. 영상이 "기본 표정 -> 액션 -> 기본 표정"이라서 앞부분을 배속으로 넘기고, 액션이 시작되는 지점에서 1배속으로 푼다.
        [Serializable]
        private class ReactionClip
        {
            public VideoClip Clip;

            [Tooltip("앞부분(기본 표정에서 액션이 시작될 때까지)의 길이(초, 영상 시간 기준). 이 지점에서 1배속으로 풀린다. 0이면 배속 없음.")]
            [Min(0f)] public float IntroSeconds;

            [Tooltip("앞부분 재생 배속.")]
            [Min(1f)] public float IntroSpeed = 4f;
        }

        [Header("화면")]
        [SerializeField] private CharacterProfileVideoView _view;

        [Header("파티")]
        [SerializeField] private PartyManager _party;
        [SerializeField] private PlayerBPartyMember _member;

        [Header("B (검사)")]
        [SerializeField] private PlayerBHealth _health;
        [SerializeField] private PlayerBDeath _death;
        [SerializeField] private PlayerBHurtbox _hurtbox;
        [SerializeField] private PlayerBDodge _dodge;
        [SerializeField] private PlayerBActionOwner _actionOwner;

        [Tooltip("B의 스킬들(E, Q, R 각각). 어느 스킬이 시전 중인지 보고 궁극기인지 가른다.")]
        [SerializeField] private PlayerBSkill[] _skills;

        [Header("바탕 영상 (반복)")]
        [SerializeField] private VideoClip _idle;

        [Tooltip("평소 영상 후보를 더 늘린다. 위 Idle과 함께 바탕으로 돌아올 때마다 직전과 다른 것을 무작위로 고른다. 비워 두면 Idle 하나만 쓴다.")]
        [SerializeField] private VideoClip[] _idleVariants;
        [SerializeField] private VideoClip _lowHp;

        [Tooltip("사망 영상. 한 번 재생하고 마지막 장면(쓰러진 모습)에서 멈춘다.")]
        [SerializeField] private ReactionClip _dead;

        [Header("반응 영상 (한 번)")]
        [Tooltip("맞았을 때. 여러 개면 번갈아 쓴다.")]
        [SerializeField] private ReactionClip[] _hits;
        [SerializeField] private ReactionClip _heal;

        [Tooltip("공격을 회피로 피했을 때.")]
        [SerializeField] private ReactionClip _evade;

        [Tooltip("극한 회피에 성공했을 때.")]
        [SerializeField] private ReactionClip _perfectDodge;

        [Tooltip("일반 공격(좌클릭 콤보)을 시작할 때.")]
        [SerializeField] private ReactionClip _attack;

        [Tooltip("공중 급강하 베기처럼 묵직한 공격을 할 때.")]
        [SerializeField] private ReactionClip _heavyAttack;

        [Tooltip("스킬을 쓸 때 (아래 궁극기 칸이 아닌 스킬).")]
        [SerializeField] private ReactionClip _skillCast;

        [Tooltip("궁극기를 쓸 때.")]
        [SerializeField] private ReactionClip _ultimate;

        [Tooltip("다른 캐릭터에서 B로 바뀌어 나올 때.")]
        [SerializeField] private ReactionClip _switchIn;

        [Header("외부에서 부르는 영상")]
        [SerializeField] private ReactionClip _victory;
        [SerializeField] private ReactionClip _stageClear;

        [Header("규칙")]
        [Tooltip("현재 체력 / 최대 체력이 이 값 이하면 LowHp 영상으로 바뀐다.")]
        [SerializeField, Range(0f, 1f)] private float _lowHpRatio = 0.3f;

        [Tooltip("이 칸의 스킬을 궁극기로 본다 (Second = Q).")]
        [SerializeField] private PlayerBSkill.SkillSlot _ultimateSlot = PlayerBSkill.SkillSlot.Second;

        [Tooltip("같은 우선순위 반응이 이 시간(초) 안에 또 오면 무시한다. 연타로 영상이 깜빡이는 것을 막는다.")]
        [SerializeField, Min(0f)] private float _minRepeatSeconds = 0.4f;

        [Tooltip("반응 영상으로 바뀔 때 섞는 시간(초). 배속으로 앞부분을 넘기므로 바탕 복귀(0.25초)보다 짧게 둔다.")]
        [SerializeField, Min(0f)] private float _reactionFadeSeconds = 0.1f;

        private VideoClip _nextIdle;  // 다음에 바탕으로 돌아올 때 쓸 평소 영상
        private bool _isDead;
        private bool _isLow;
        private float _previousHealth;
        private int _hitIndex;
        private Reaction _reaction;
        private float _reactionStartTime;

        private void Awake()
        {
            if (_view == null)
            {
                Debug.LogError("PlayerBProfileVideoBinder에 영상 표시(CharacterProfileVideoView)가 연결되지 않았습니다.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.Changed += HandleHealthChanged;
                _health.Died += HandleDied;
            }

            if (_death != null) { _death.Revived += HandleRevived; }
            if (_hurtbox != null)
            {
                _hurtbox.Damaged += HandleDamaged;
                _hurtbox.Evaded += HandleEvaded;
            }

            if (_dodge != null) { _dodge.PerfectDodgeEvaded += HandlePerfectDodge; }
            if (_actionOwner != null) { _actionOwner.ActionChanged += HandleActionChanged; }
            if (_party != null) { _party.Switched += HandleSwitched; }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Changed -= HandleHealthChanged;
                _health.Died -= HandleDied;
            }

            if (_death != null) { _death.Revived -= HandleRevived; }
            if (_hurtbox != null)
            {
                _hurtbox.Damaged -= HandleDamaged;
                _hurtbox.Evaded -= HandleEvaded;
            }

            if (_dodge != null) { _dodge.PerfectDodgeEvaded -= HandlePerfectDodge; }
            if (_actionOwner != null) { _actionOwner.ActionChanged -= HandleActionChanged; }
            if (_party != null) { _party.Switched -= HandleSwitched; }
        }

        private void Start()
        {
            if (_health != null)
            {
                // 시작 때 꺼져 있는 캐릭터는 아직 Awake 전이라 체력이 0이다. 그런 경우 가득 찬 것으로 본다
                bool awake = _health.gameObject.activeInHierarchy;
                float current = awake ? _health.Current : _health.Max;

                _isDead = awake && _health.IsDead;
                _isLow = IsLow(current, _health.Max);
                _previousHealth = current;
            }

            ApplyBase();
        }

        // 스테이지 클리어 등 외부에서 부른다. 죽어 있으면 무시한다.
        public void PlayVictory()
        {
            React(_victory, Reaction.Hit);
        }

        public void PlayStageClear()
        {
            React(_stageClear, Reaction.Hit);
        }

        // ───────────── 바탕 ─────────────

        // 반응이 끝났거나 상태가 바뀌었을 때 지금 상태에 맞는 바탕 영상으로 돌아간다
        private void ApplyBase()
        {
            _reaction = Reaction.None;

            if (_isDead)
            {
                if (_dead != null && _dead.Clip != null && _view.CurrentClip != _dead.Clip)
                {
                    _view.PlayOnce(_dead.Clip, null, _reactionFadeSeconds, _dead.IntroSeconds, _dead.IntroSpeed);
                }

                return;
            }

            VideoClip baseClip = BaseClip();

            _view.SetReturnClip(baseClip);
            _view.PlayLoop(baseClip);

            // 평소 영상을 틀었으면 다음에 돌아올 때 쓸 영상을 미리 정해 둔다 (미리 준비해 두려면 돌아가기 전에 알아야 한다)
            if (baseClip == _nextIdle)
            {
                _nextIdle = PickIdle(baseClip);
            }
        }

        // 지금 상태에 맞는 바탕 영상. 체력이 낮으면 LowHp, 아니면 미리 정해 둔 평소 영상
        private VideoClip BaseClip()
        {
            if (_isLow && _lowHp != null)
            {
                return _lowHp;
            }

            if (_nextIdle == null)
            {
                _nextIdle = PickIdle(null);
            }

            return _nextIdle;
        }

        // Idle 후보 중 하나를 무작위로 고른다. 후보가 둘 이상이면 직전(previous)과 같은 것은 피한다
        private VideoClip PickIdle(VideoClip previous)
        {
            int count = 1 + (_idleVariants != null ? _idleVariants.Length : 0);
            VideoClip pick = _idle;

            for (int attempt = 0; attempt < 8; attempt++)
            {
                int index = UnityEngine.Random.Range(0, count);
                VideoClip candidate = index == 0 ? _idle : _idleVariants[index - 1];

                if (candidate == null)
                {
                    continue;
                }

                pick = candidate;

                if (candidate != previous)
                {
                    break;
                }
            }

            return pick;
        }

        private bool IsLow(float current, float max)
        {
            return max > 0f && current > 0f && current / max <= _lowHpRatio;
        }

        // ───────────── 반응 ─────────────

        private void React(ReactionClip reaction, Reaction level)
        {
            if (reaction == null || reaction.Clip == null || _isDead || _view == null)
            {
                return;
            }

            if (_reaction != Reaction.None)
            {
                if (level < _reaction)
                {
                    return;
                }

                if (level == _reaction && Time.unscaledTime - _reactionStartTime < _minRepeatSeconds)
                {
                    return;
                }
            }

            _reaction = level;
            _reactionStartTime = Time.unscaledTime;
            _view.SetReturnClip(BaseClip());
            _view.PlayOnce(reaction.Clip, ApplyBase, _reactionFadeSeconds, reaction.IntroSeconds, reaction.IntroSpeed);
        }

        private void HandleHealthChanged(float current, float max)
        {
            bool wasLow = _isLow;
            _isLow = IsLow(current, max);

            if (current > _previousHealth)
            {
                React(_heal, Reaction.Soft);
            }

            _previousHealth = current;

            // 반응 영상이 끝나면 ApplyBase가 새 상태를 읽으므로, 반응이 없을 때만 바로 바꾼다
            if (_isLow != wasLow && _reaction == Reaction.None)
            {
                ApplyBase();
            }
        }

        private void HandleDied()
        {
            _isDead = true;
            ApplyBase();
        }

        private void HandleRevived()
        {
            _isDead = false;

            if (_health != null)
            {
                _isLow = IsLow(_health.Current, _health.Max);
                _previousHealth = _health.Current;
            }

            ApplyBase();
            React(_heal, Reaction.Soft);
        }

        private void HandleDamaged(DamageInfo info)
        {
            if (_hits == null || _hits.Length == 0)
            {
                return;
            }

            ReactionClip reaction = _hits[_hitIndex % _hits.Length];
            _hitIndex++;
            React(reaction, Reaction.Hit);
        }

        // 피한 공격마다 불린다. 극한 회피 성공이면 HandlePerfectDodge가 먼저 높은 우선순위로 재생하므로 여기서는 무시된다
        private void HandleEvaded(DamageInfo info)
        {
            React(_evade, Reaction.Soft);
        }

        private void HandlePerfectDodge()
        {
            React(_perfectDodge, Reaction.Perfect);
        }

        private void HandleActionChanged(PlayerBActionType previous, PlayerBActionType next)
        {
            switch (next)
            {
                case PlayerBActionType.Attack:
                    React(_attack, Reaction.Attack);
                    break;
                case PlayerBActionType.AirAttack:
                    React(_heavyAttack, Reaction.Attack);
                    break;
                case PlayerBActionType.Skill:
                    React(IsUltimateCasting() ? _ultimate : _skillCast, Reaction.Skill);
                    break;
            }
        }

        private bool IsUltimateCasting()
        {
            if (_skills == null)
            {
                return false;
            }

            for (int i = 0; i < _skills.Length; i++)
            {
                if (_skills[i] != null && _skills[i].IsCasting && _skills[i].Slot == _ultimateSlot)
                {
                    return true;
                }
            }

            return false;
        }

        private void HandleSwitched(IPartyMember previous, IPartyMember next)
        {
            if (_member != null && ReferenceEquals(next, _member))
            {
                React(_switchIn, Reaction.Soft);
            }
        }
    }
}
