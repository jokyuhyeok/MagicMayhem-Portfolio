using UnityEngine;

namespace UI
{
    // 전투 HUD(CombatHudView)와 A/B 캐릭터를 이어 준다. 값을 읽어 HUD에 넘기기만 하고 게임 규칙은 건드리지 않는다.
    //   체력/사망/소생 : 각 캐릭터의 Health·Death 이벤트
    //   조작 캐릭터 표시, 스킬 아이콘 : PartyManager.Switched
    //   스킬 쿨타임(조작 중인 캐릭터만), 교체 칸 상태/쿨타임 : 매 프레임 읽는다
    public class CombatHudBinder : MonoBehaviour
    {
        private const int HudSkillSlotCount = 3;

        [Header("HUD")]
        [SerializeField] private CombatHudView _hud;

        [Header("파티")]
        [SerializeField] private PartyManager _party;
        [SerializeField] private PlayerAPartyMember _memberA;
        [SerializeField] private PlayerBPartyMember _memberB;

        [Header("A (대리)")]
        [SerializeField] private PlayerAHealth _healthA;
        [SerializeField] private PlayerADeath _deathA;
        [SerializeField] private PlayerASkill _skillA;
        [SerializeField] private string _nameA = "대리";

        [Tooltip("HUD 0, 1, 2번 칸(Q, E, R)이 읽을 PlayerASkill의 슬롯 번호. 기본은 1, 2, 3이다 (0번 슬롯은 HUD에 칸이 없다).")]
        [SerializeField] private int[] _slotMapA = { 1, 2, 3 };

        [Header("B (부장)")]
        [SerializeField] private PlayerBHealth _healthB;
        [SerializeField] private PlayerBDeath _deathB;

        [Tooltip("B의 스킬 컴포넌트들. 어느 칸에 보일지는 아래 Slot Map B가 정한다.")]
        [SerializeField] private PlayerBSkill[] _skillsB;

        [Tooltip("HUD 0, 1, 2번 칸이 읽을 B의 키 슬롯. 0 = First(E), 1 = Second(Q), 2 = Third(R), 3 = Fourth. 기본은 0, 1, 2 그대로다.")]
        [SerializeField] private int[] _slotMapB = { 0, 1, 2 };
        [SerializeField] private string _nameB = "부장";

        private readonly PlayerBSkill[] _slotSkillsB = new PlayerBSkill[HudSkillSlotCount];

        // 죽은 캐릭터는 현재 체력이 0이라, 아직 Awake 전이라 0인 캐릭터와 구분하려고 기록한다
        private bool _deadA;
        private bool _deadB;

        // 지금 조작 중인 캐릭터. PartyManager가 정한 값을 그대로 읽는다 (따로 저장하지 않는다). 파티가 없으면 A
        private HudCharacter Active =>
            _party != null && _memberB != null && ReferenceEquals(_party.Current, _memberB)
                ? HudCharacter.B
                : HudCharacter.A;

        private void Awake()
        {
            if (_hud == null)
            {
                Debug.LogError("CombatHudBinder에 HUD가 연결되지 않았습니다.", this);
                enabled = false;

                return;
            }

            MapBSkills();
        }

        private void OnEnable()
        {
            if (_healthA != null) { _healthA.Changed += HandleHealthChangedA; }
            if (_healthB != null) { _healthB.Changed += HandleHealthChangedB; }
            if (_healthA != null) { _healthA.Died += HandleDiedA; }
            if (_healthB != null) { _healthB.Died += HandleDiedB; }
            if (_deathA != null) { _deathA.Revived += HandleRevivedA; }
            if (_deathB != null) { _deathB.Revived += HandleRevivedB; }

            if (_party != null) { _party.Switched += HandleSwitched; }

            CommonStatManager.Changed += HandleCommonStatChanged;
            GameFlow.SkillProgressChanged += HandleSkillProgressChanged;
        }

        private void OnDisable()
        {
            if (_healthA != null) { _healthA.Changed -= HandleHealthChangedA; }
            if (_healthB != null) { _healthB.Changed -= HandleHealthChangedB; }
            if (_healthA != null) { _healthA.Died -= HandleDiedA; }
            if (_healthB != null) { _healthB.Died -= HandleDiedB; }
            if (_deathA != null) { _deathA.Revived -= HandleRevivedA; }
            if (_deathB != null) { _deathB.Revived -= HandleRevivedB; }

            if (_party != null) { _party.Switched -= HandleSwitched; }

            CommonStatManager.Changed -= HandleCommonStatChanged;
            GameFlow.SkillProgressChanged -= HandleSkillProgressChanged;
        }

        // 스킬이 해금되면 잠금 표시를 바로 푼다
        private void HandleSkillProgressChanged()
        {
            if (_hud != null) ApplySkillSlots(Active);
        }

        // PartyManager.Start가 시작 캐릭터를 정한 뒤에 초기 표시를 맞춘다 (이 Start가 먼저 불려도 시작 캐릭터는 인스펙터 값으로 안다)
        private void Start()
        {
            _hud.SetCharacterName(HudCharacter.A, _nameA);
            _hud.SetCharacterName(HudCharacter.B, _nameB);

            // 시작 때 꺼져 있는 캐릭터는 아직 Awake 전이라 체력이 0이다. 그런 경우 가득 찬 것으로 그린다
            SetInitialHealth(HudCharacter.A, _healthA);
            SetInitialHealth(HudCharacter.B, _healthB);
            _hud.SetDead(HudCharacter.A, false);
            _hud.SetDead(HudCharacter.B, false);

            _hud.ShowActiveCharacter(Active, true);

            ApplySkillSlots(Active);
            _hud.SetSwapState(_party != null ? HudSwapState.Ready : HudSwapState.Disabled);
        }

        private void Update()
        {
            UpdateSkillCooldowns();
            UpdateSwap();
        }

        // ───────────── 체력 / 사망 ─────────────

        private void SetInitialHealth(HudCharacter character, Component health)
        {
            if (health == null)
            {
                return;
            }

            if (character == HudCharacter.A)
            {
                _hud.SetHealth(character, health.gameObject.activeInHierarchy ? _healthA.Current : _healthA.Max, _healthA.Max);
            }
            else
            {
                _hud.SetHealth(character, health.gameObject.activeInHierarchy ? _healthB.Current : _healthB.Max, _healthB.Max);
            }
        }

        private void HandleHealthChangedA(float current, float max)
        {
            _hud.SetHealth(HudCharacter.A, current, max);
        }

        private void HandleHealthChangedB(float current, float max)
        {
            _hud.SetHealth(HudCharacter.B, current, max);
        }

        private void HandleDiedA()
        {
            _deadA = true;
            _hud.SetDead(HudCharacter.A, true);
        }

        private void HandleDiedB()
        {
            _deadB = true;
            _hud.SetDead(HudCharacter.B, true);
        }

        // 최대 체력 증강은 교체로 꺼져 있는 캐릭터의 Health에는 알림이 가지 않으므로, HUD가 직접 받아 두 캐릭터를 다시 그린다
        private void HandleCommonStatChanged(CommonStat stat)
        {
            if (stat != CommonStat.MaxHealth)
            {
                return;
            }

            if (_healthA != null)
            {
                _hud.SetHealth(HudCharacter.A, DisplayHealth(_healthA.Current, _healthA.Max, _deadA), _healthA.Max);
            }

            if (_healthB != null)
            {
                _hud.SetHealth(HudCharacter.B, DisplayHealth(_healthB.Current, _healthB.Max, _deadB), _healthB.Max);
            }
        }

        // 살아 있는데 현재 체력이 0이면 아직 Awake 전이라 가득 찬 것으로 그린다 (켜질 때 최대치로 채워진다)
        private static float DisplayHealth(float current, float max, bool dead)
        {
            return current <= 0f && !dead ? max : current;
        }

        private void HandleRevivedA()
        {
            _deadA = false;
            _hud.SetDead(HudCharacter.A, false);

            if (_healthA != null)
            {
                _hud.SetHealth(HudCharacter.A, _healthA.Current, _healthA.Max);
            }
        }

        private void HandleRevivedB()
        {
            _deadB = false;
            _hud.SetDead(HudCharacter.B, false);

            if (_healthB != null)
            {
                _hud.SetHealth(HudCharacter.B, _healthB.Current, _healthB.Max);
            }
        }

        // ───────────── 교체 ─────────────

        private void HandleSwitched(IPartyMember previous, IPartyMember next)
        {
            _hud.ShowActiveCharacter(Active);
            ApplySkillSlots(Active);
            UpdateSkillCooldowns();
        }

        private void UpdateSwap()
        {
            // 파티가 없는 씬(A만 있는 테스트 씬)에서는 교체 칸을 비활성으로 둔다
            if (_party == null)
            {
                return;
            }

            HudCharacter other = Active == HudCharacter.A ? HudCharacter.B : HudCharacter.A;
            float remaining = _party.SwitchCooldownRemaining;

            if (IsDead(other))
            {
                _hud.SetSwapState(HudSwapState.Disabled);
            }
            else if (remaining > 0f)
            {
                _hud.SetSwapState(HudSwapState.Locked);
                _hud.SetSwapCooldown(remaining, _party.SwitchCooldownDuration);
            }
            else
            {
                _hud.SetSwapState(HudSwapState.Ready);
            }
        }

        private bool IsDead(HudCharacter character)
        {
            if (character == HudCharacter.A)
            {
                return _healthA != null && _healthA.IsDead;
            }

            return _healthB != null && _healthB.IsDead;
        }

        // ───────────── 스킬 ─────────────

        private void MapBSkills()
        {
            if (_skillsB == null)
            {
                return;
            }

            // HUD 칸마다 Slot Map B가 가리키는 키 슬롯의 스킬을 찾아 넣는다
            for (int i = 0; i < HudSkillSlotCount; i++)
            {
                int keySlot = GetMappedSlot(_slotMapB, i);

                foreach (PlayerBSkill skill in _skillsB)
                {
                    if (skill != null && (int)skill.Slot == keySlot)
                    {
                        _slotSkillsB[i] = skill;
                        break;
                    }
                }
            }
        }

        // 인스펙터 매핑에서 HUD 칸 i가 읽을 슬롯 번호. 비었거나 모자라면 칸 번호 그대로
        private static int GetMappedSlot(int[] map, int hudSlot)
        {
            return map != null && hudSlot < map.Length ? map[hudSlot] : hudSlot;
        }

        // 스킬이 없거나 아직 해금되지 않은 칸은 잠근다. HUD 칸 번호는 Q, E, R 순서로 SkillKey 값과 같다. 캐릭터별 아이콘과 전환 연출은 View가 담당한다.
        private void ApplySkillSlots(HudCharacter character)
        {
            int count = Mathf.Min(_hud.SkillSlotCount, HudSkillSlotCount);

            for (int i = 0; i < count; i++)
            {
                _hud.SetSkillLocked(i, !HasSkill(character, i) || !Skill.SkillUnlocks.IsUnlocked((Skill.SkillKey)i));
            }
        }

        private bool HasSkill(HudCharacter character, int slot)
        {
            if (character == HudCharacter.A)
            {
                return _skillA != null && _skillA.GetSlotSkill(GetMappedSlot(_slotMapA, slot)) != null;
            }

            return _slotSkillsB[slot] != null;
        }

        private void UpdateSkillCooldowns()
        {
            HudCharacter active = Active;
            int count = Mathf.Min(_hud.SkillSlotCount, HudSkillSlotCount);

            for (int i = 0; i < count; i++)
            {
                if (!HasSkill(active, i))
                {
                    continue;
                }

                if (active == HudCharacter.A)
                {
                    int slotA = GetMappedSlot(_slotMapA, i);
                    PlayerASkillData data = _skillA.GetSlotSkill(slotA);
                    _hud.SetSkillInUse(i, _skillA.IsCasting && _skillA.ActiveSkill == data);
                    _hud.SetSkillCooldown(i, _skillA.GetSlotCooldownRemaining(slotA), data.Cooldown);
                }
                else
                {
                    PlayerBSkill skill = _slotSkillsB[i];
                    _hud.SetSkillInUse(i, skill.IsCasting);
                    _hud.SetSkillCooldown(i, skill.CooldownRemaining, skill.CooldownDuration);
                }
            }
        }
    }
}
