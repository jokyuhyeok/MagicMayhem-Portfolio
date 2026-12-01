using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Serialization;

namespace UI
{
    // HUD에 표시되는 두 캐릭터. A = 대리(번개·쌍권총), B = 부장(불·검).
    public enum HudCharacter
    {
        A,
        B,
    }

    // 교체 칸의 표시 상태.
    public enum HudSwapState
    {
        // 교체할 수 있다.
        Ready,

        // 이전 캐릭터가 퇴장 중이거나 쿨타임 중이라 잠겨 있다.
        Locked,

        // 돌아갈 캐릭터가 사망해서 쓸 수 없다(회색).
        Disabled,
    }

    // 전투 HUD의 표시만 담당한다. 게임 규칙(체력 계산, 교체 판정, 쿨타임 계산)은 넣지 않는다.
    // 기능 담당자는 값이 바뀔 때 아래 public 메서드만 호출하면 된다.
    public class CombatHudView : MonoBehaviour
    {
        [Serializable]
        private class CharacterCard
        {
            [FormerlySerializedAs("hpFill")] public Image HpFill;
            [FormerlySerializedAs("deadOverlay")] public GameObject DeadOverlay;

            [Tooltip("선택. 이름 글자를 만들었으면 연결한다.")]
            [FormerlySerializedAs("nameText")] public TMP_Text NameText;

            public Image NameArtwork;
            public string ArtworkName;

            [Tooltip("선택. HP 숫자 글자를 만들었으면 연결한다.")]
            [FormerlySerializedAs("hpText")] public TMP_Text HpText;
        }

        [Serializable]
        private class CharacterSkillIcons
        {
            public Sprite Q;
            public Sprite E;
            public Sprite R;
            public Sprite BasicAttack;

            public Sprite Get(int slot) => slot == 0 ? Q : slot == 1 ? E : R;
        }

        [Serializable]
        private class SkillSlot
        {
            [FormerlySerializedAs("icon")] public Image Icon;
            [FormerlySerializedAs("lockIcon")] public GameObject LockIcon;
            [FormerlySerializedAs("cooldown")] public Image Cooldown;
            [FormerlySerializedAs("frame")] public Image Frame;

            [Tooltip("선택. 남은 쿨타임 숫자 글자를 만들었으면 연결한다.")]
            [FormerlySerializedAs("cooldownText")] public TMP_Text CooldownText;

            [Tooltip("스킬 사용 중에만 나타나는 장식 테두리.")]
            public Image UseGlow;

            [Tooltip("스킬 사용 중 원을 따라 회전하는 별자리.")]
            public RectTransform UseOrbit;

            [NonSerialized] public bool WasCoolingDown;
            [NonSerialized] public bool IsLocked;
            [NonSerialized] public bool IsInUse;
            [NonSerialized] public Coroutine ReadyBlink;
            [NonSerialized] public Sprite DefaultIcon;
            [NonSerialized] public Sprite TargetIcon;
            [NonSerialized] public Quaternion IconRotation;
        }

        [Serializable]
        private class SwapSlot
        {
            [FormerlySerializedAs("icon")] public Image Icon;
            [FormerlySerializedAs("cooldown")] public Image Cooldown;
            [FormerlySerializedAs("frame")] public Image Frame;

            [Tooltip("선택. 잠겨 있는 동안 보일 자물쇠. 쿨타임 덮개와 함께 표시된다.")]
            [FormerlySerializedAs("lockIcon")] public GameObject LockIcon;
        }

        [Serializable]
        private class EliteStatus
        {
            [FormerlySerializedAs("root")] public GameObject Root;
            [FormerlySerializedAs("hpFill")] public Image HpFill;
            public Image HpFillOrange;
            public Image HpFillRed;
            [FormerlySerializedAs("groggyFill")] public Image GroggyFill;
            [FormerlySerializedAs("groggyDrainingColor")] public Color GroggyDrainingColor = Color.gray;

            public Color UpperHealthColor = new(1f, 0.82f, 0.25f);
            public Color MiddleHealthColor = new(1f, 0.47f, 0.2f);
            public Color LowerHealthColor = new(1f, 0.27f, 0.36f);

            [Tooltip("선택. 엘리트·보스 이름 글자를 만들었으면 연결한다.")]
            [FormerlySerializedAs("nameText")] public TMP_Text NameText;

            public Image NameArtwork;
            public string ArtworkName;

            [NonSerialized] public Color GroggyNormalColor;
            [NonSerialized] public bool HasGroggyNormalColor;
        }

        private const string StateIdleA = "PortraitAIdle";
        private const string StateIdleB = "PortraitBIdle";
        private const string StateToA = "PortraitFlipToA";
        private const string StateToB = "PortraitFlipToB";

        private const float FrameAlphaReady = 0.95f;
        private const float FrameAlphaDim = 0.38f;
        private const float IconAlphaDim = 0.35f;
        private const float ReadyFlashScale = 1.15f;
        private const int ReadyBlinkCount = 3;
        private const float ReadyBlinkInterval = 0.16f;
        private const float ReadyBlinkLowAlpha = 0.2f;
        private const float UseGlowMinAlpha = 0.65f;
        private const float UseGlowMaxAlpha = 0.95f;
        private const float UseGlowPulseSpeed = 9f;
        private const float UseOrbitDegreesPerSecond = 150f;

        [Header("교체 연출")]
        [SerializeField] private Animator _animator;

        [Tooltip("켜 두면 교체 칸을 눌러 연출만 미리 본다. 실제 교체 기능을 연결한 뒤에는 끈다.")]
        [SerializeField] private bool _previewSwapOnClick = true;

        [Header("캐릭터 카드")]
        [SerializeField] private CharacterCard _cardA;
        [SerializeField] private CharacterCard _cardB;

        [Header("스킬 칸 (0, 1, 2번)")]
        [SerializeField] private SkillSlot[] _skills;

        [Header("일반공격 아이콘")]
        [SerializeField] private Image _basicAttackIcon;
        private readonly SkillSlot _basicAttack = new SkillSlot();

        [Header("캐릭터별 아이콘 (Q / E / R / 일반공격)")]
        [SerializeField] private CharacterSkillIcons _iconsA = new CharacterSkillIcons();
        [SerializeField] private CharacterSkillIcons _iconsB = new CharacterSkillIcons();
        [SerializeField, Min(0f)] private float _iconFlipDuration = 0.3f;

        private bool _iconsInitialized;
        private bool _flippingIcons;
        private float _iconFlipElapsed;

        [Header("교체 칸")]
        [SerializeField] private SwapSlot _swap;

        [Header("엘리트·보스")]
        [SerializeField] private EliteStatus _elite;

        private void Awake()
        {
            // HP가 깎이면 잔상·번쩍임·흔들림 (HpBarJuice가 fillAmount 변화를 보고 알아서 처리한다)
            foreach (CharacterCard card in new[] { _cardA, _cardB })
                if (card != null && card.HpFill != null)
                    UI.Common.HpBarJuice.AddTo(card.HpFill, card.HpFill.transform.parent as RectTransform, 6f);
            if (_elite != null)
                foreach (Image fill in new[] { _elite.HpFill, _elite.HpFillOrange, _elite.HpFillRed })
                    if (fill != null)
                        UI.Common.HpBarJuice.AddTo(fill, fill.transform.parent as RectTransform, 4f);

            _basicAttack.Icon = _basicAttackIcon;
            InitializeIcon(_basicAttack);
            if (_skills == null)
            {
                return;
            }

            foreach (SkillSlot slot in _skills)
            {
                if (slot != null)
                {
                    InitializeIcon(slot);

                    SetAlpha(slot.UseGlow, 0f);
                    SetUseOrbit(slot, false);
                }
            }
        }

        private static void InitializeIcon(SkillSlot slot)
        {
            if (slot.Icon != null)
            {
                slot.DefaultIcon = slot.Icon.sprite;
                slot.TargetIcon = slot.DefaultIcon;
                slot.IconRotation = slot.Icon.rectTransform.localRotation;
            }
        }

        private void Update()
        {
            UpdateIconFlip(Time.unscaledDeltaTime);

            if (_skills == null)
            {
                return;
            }

            float pulse = (Mathf.Sin(Time.time * UseGlowPulseSpeed) + 1f) * 0.5f;
            foreach (SkillSlot slot in _skills)
            {
                if (slot != null && slot.IsInUse && !slot.IsLocked)
                {
                    SetAlpha(slot.UseGlow, Mathf.Lerp(UseGlowMinAlpha, UseGlowMaxAlpha, pulse));
                    UpdateUseOrbit(slot, Time.deltaTime);
                }
            }
        }

        private void OnDisable()
        {
            CompleteIconFlip();

            if (_skills == null)
            {
                return;
            }

            foreach (SkillSlot slot in _skills)
            {
                if (slot == null)
                {
                    continue;
                }

                StopReadyBlink(slot);
                slot.IsInUse = false;
                SetAlpha(slot.UseGlow, 0f);
                SetUseOrbit(slot, false);
            }
        }

        // 지금 HUD에서 '현재 조작 캐릭터' 자리에 표시 중인 캐릭터.
        public HudCharacter ActiveCharacter { get; private set; } = HudCharacter.A;

        public int SkillSlotCount => _skills != null ? _skills.Length : 0;

        // ───────────── 캐릭터 카드 ─────────────

        // 캐릭터의 현재/최대 체력을 표시한다. 체력이 바뀔 때마다 호출한다.
        public void SetHealth(HudCharacter character, float current, float max)
        {
            CharacterCard card = GetCard(character);
            float ratio = max > 0f ? Mathf.Clamp01(current / max) : 0f;

            if (card.HpFill != null)
            {
                card.HpFill.fillAmount = ratio;
            }

            if (card.HpText != null)
            {
                card.HpText.text = $"{Mathf.CeilToInt(Mathf.Max(0f, current))} / {Mathf.CeilToInt(max)}";
            }
        }

        public void SetCharacterName(HudCharacter character, string displayName)
        {
            CharacterCard card = GetCard(character);

            bool useArtwork = card.NameArtwork != null && card.ArtworkName == displayName;
            if (card.NameText != null)
            {
                card.NameText.text = displayName;
                card.NameText.gameObject.SetActive(!useArtwork);
            }

            if (card.NameArtwork != null)
            {
                card.NameArtwork.enabled = useArtwork;
            }
        }

        // 사망하면 true(초상·체력 영역이 붉어짐), 소생하면 false.
        public void SetDead(HudCharacter character, bool isDead)
        {
            CharacterCard card = GetCard(character);

            if (card.DeadOverlay != null)
            {
                card.DeadOverlay.SetActive(isDead);
            }
        }

        // 교체가 '성공'했을 때만 호출한다. 새로 조작하게 된 캐릭터를 넘기면 카드가 자리를 바꾼다.
        // 이미 그 캐릭터가 표시 중이면 아무 일도 하지 않으므로, 실패한 입력에 연출이 반복되지 않는다.
        public void ShowActiveCharacter(HudCharacter character, bool instant = false)
        {
            if (!_iconsInitialized || character != ActiveCharacter || instant)
            {
                ChangeSkillIcons(character, instant || !_iconsInitialized);
            }

            if (character == ActiveCharacter)
            {
                return;
            }

            ActiveCharacter = character;

            if (_animator == null)
            {
                return;
            }

            bool toA = character == HudCharacter.A;
            string state = instant ? (toA ? StateIdleA : StateIdleB) : (toA ? StateToA : StateToB);
            _animator.Play(state, 0, 0f);
        }

        private void ChangeSkillIcons(HudCharacter character, bool instant)
        {
            CompleteIconFlip();
            _iconsInitialized = true;
            CharacterSkillIcons icons = character == HudCharacter.A ? _iconsA : _iconsB;
            _basicAttack.TargetIcon = icons != null && icons.BasicAttack != null ? icons.BasicAttack : _basicAttack.DefaultIcon;

            if (_skills == null)
            {
                return;
            }

            for (int i = 0; i < _skills.Length && i < 3; i++)
            {
                SkillSlot slot = _skills[i];
                if (slot == null || slot.Icon == null)
                {
                    continue;
                }

                Sprite icon = icons != null ? icons.Get(i) : null;
                slot.TargetIcon = icon != null ? icon : slot.DefaultIcon;
            }

            _iconFlipElapsed = 0f;
            _flippingIcons = !instant && isActiveAndEnabled && _iconFlipDuration > 0f;
            if (!_flippingIcons)
            {
                CompleteIconFlip();
            }
        }

        private void UpdateIconFlip(float deltaTime)
        {
            if (!_flippingIcons)
            {
                return;
            }

            _iconFlipElapsed += deltaTime;
            float t = _iconFlipDuration > 0f ? Mathf.Clamp01(_iconFlipElapsed / _iconFlipDuration) : 1f;
            if (t >= 1f)
            {
                CompleteIconFlip();
                return;
            }

            bool secondHalf = t >= 0.5f;
            float angle = secondHalf ? Mathf.Lerp(90f, 0f, (t - 0.5f) * 2f) : Mathf.Lerp(0f, -90f, t * 2f);
            for (int i = 0; i < 4; i++)
            {
                SkillSlot slot = GetIconSlot(i);
                if (slot == null || slot.Icon == null)
                {
                    continue;
                }

                if (secondHalf)
                {
                    slot.Icon.sprite = slot.TargetIcon;
                }

                slot.Icon.rectTransform.localRotation = slot.IconRotation * Quaternion.Euler(0f, angle, 0f);
            }
        }

        private void CompleteIconFlip()
        {
            _flippingIcons = false;
            if (_skills == null || !_iconsInitialized)
            {
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                SkillSlot slot = GetIconSlot(i);
                if (slot != null && slot.Icon != null)
                {
                    slot.Icon.sprite = slot.TargetIcon;
                    slot.Icon.rectTransform.localRotation = slot.IconRotation;
                }
            }
        }

        private SkillSlot GetIconSlot(int index)
        {
            return index == 3 ? _basicAttack : index < _skills.Length ? _skills[index] : null;
        }

        // ───────────── 교체 칸 ─────────────

        public void SetSwapState(HudSwapState state)
        {
            if (_swap == null)
            {
                return;
            }

            bool ready = state == HudSwapState.Ready;
            SetAlpha(_swap.Frame, ready ? FrameAlphaReady : FrameAlphaDim);
            SetAlpha(_swap.Icon, ready ? 1f : IconAlphaDim);

            if (_swap.LockIcon != null)
            {
                _swap.LockIcon.SetActive(state == HudSwapState.Locked);
            }

            if (state != HudSwapState.Locked)
            {
                SetCooldownFill(_swap.Cooldown, 0f);
            }
        }

        // 교체 쿨타임 진행. remaining이 0이면 덮개가 사라진다.
        public void SetSwapCooldown(float remaining, float duration)
        {
            if (_swap == null)
            {
                return;
            }

            SetCooldownFill(_swap.Cooldown, duration > 0f ? Mathf.Clamp01(remaining / duration) : 0f);
        }

        // ───────────── 스킬 칸 ─────────────

        // 스킬 사용 중 표시. 사용을 시작하면 true(칸 전체가 회색으로 고정), 정상적으로 끝나면 false를 넘긴다.
        // false 뒤에 SetSkillCooldown을 호출하면 그때부터 회색이 시계방향으로 걷힌다.
        // 사용 중에는 SetSkillCooldown 호출을 무시하므로 회색이 미리 줄어들지 않는다.
        public void SetSkillInUse(int slotIndex, bool inUse)
        {
            if (!TryGetSkill(slotIndex, out SkillSlot slot) || slot.IsLocked)
            {
                return;
            }

            if (slot.IsInUse == inUse)
            {
                return;
            }

            slot.IsInUse = inUse;
            slot.WasCoolingDown = false;
            StopReadyBlink(slot);
            SetCooldownFill(slot.Cooldown, inUse ? 1f : 0f);
            SetAlpha(slot.Icon, inUse ? 0.5f : 1f);
            SetAlpha(slot.UseGlow, inUse ? UseGlowMaxAlpha : 0f);
            SetUseOrbit(slot, inUse);

            if (slot.CooldownText != null)
            {
                slot.CooldownText.gameObject.SetActive(false);
            }
        }

        // 스킬 쿨타임 진행. 매 프레임 또는 값이 바뀔 때 호출한다.
        // remaining이 0이 되는 순간 테두리가 몇 번 점멸해 다시 쓸 수 있음을 알린다.
        public void SetSkillCooldown(int slotIndex, float remaining, float duration)
        {
            if (!TryGetSkill(slotIndex, out SkillSlot slot) || slot.IsLocked || slot.IsInUse)
            {
                return;
            }

            float ratio = duration > 0f ? Mathf.Clamp01(remaining / duration) : 0f;
            bool coolingDown = ratio > 0f;

            SetCooldownFill(slot.Cooldown, ratio);
            SetAlpha(slot.Icon, coolingDown ? 0.18f : 1f);

            if (slot.CooldownText != null)
            {
                slot.CooldownText.gameObject.SetActive(coolingDown);
                slot.CooldownText.text = remaining.ToString("0.0");
            }

            if (slot.WasCoolingDown && !coolingDown && slot.Frame != null && isActiveAndEnabled)
            {
                StopReadyBlink(slot);
                slot.ReadyBlink = StartCoroutine(BlinkReady(slot));
            }

            slot.WasCoolingDown = coolingDown;
        }

        // 미습득(true)이면 자물쇠를 보이고 칸을 흐리게 한다. 습득하면 false.
        public void SetSkillLocked(int slotIndex, bool isLocked)
        {
            if (!TryGetSkill(slotIndex, out SkillSlot slot))
            {
                return;
            }

            slot.IsLocked = isLocked;
            slot.IsInUse = false;
            slot.WasCoolingDown = false;
            StopReadyBlink(slot);

            if (slot.Icon != null)
            {
                slot.Icon.gameObject.SetActive(!isLocked);
            }

            if (slot.LockIcon != null)
            {
                slot.LockIcon.SetActive(isLocked);
            }

            SetAlpha(slot.Icon, 1f);
            SetAlpha(slot.Frame, isLocked ? FrameAlphaDim : FrameAlphaReady);
            SetAlpha(slot.UseGlow, 0f);
            SetUseOrbit(slot, false);
            SetCooldownFill(slot.Cooldown, 0f);

            if (slot.CooldownText != null)
            {
                slot.CooldownText.gameObject.SetActive(false);
            }
        }

        // ───────────── 엘리트·보스 ─────────────

        public void SetEliteVisible(bool isVisible)
        {
            if (_elite != null && _elite.Root != null)
            {
                _elite.Root.SetActive(isVisible);
            }
        }

        public void SetEliteName(string displayName)
        {
            if (_elite != null && _elite.NameText != null)
            {
                _elite.NameText.text = displayName;
            }
        }

        public void SetEliteHealth(float current, float max)
        {
            if (_elite != null && _elite.HpFill != null)
            {
                float ratio = max > 0f ? Mathf.Clamp01(current / max) : 0f;
                _elite.HpFill.fillAmount = Mathf.Clamp01(ratio * 3f - 2f);
                _elite.HpFill.color = _elite.UpperHealthColor;
                if (_elite.HpFillOrange != null)
                {
                    _elite.HpFillOrange.fillAmount = Mathf.Clamp01(ratio * 3f - 1f);
                    _elite.HpFillOrange.color = _elite.MiddleHealthColor;
                }
                if (_elite.HpFillRed != null)
                {
                    _elite.HpFillRed.fillAmount = Mathf.Clamp01(ratio * 3f);
                    _elite.HpFillRed.color = _elite.LowerHealthColor;
                }
            }
        }

        // 그로기 축적 비율(0~1).
        public void SetEliteGroggy(float ratio)
        {
            if (_elite != null && _elite.GroggyFill != null)
            {
                _elite.GroggyFill.fillAmount = Mathf.Clamp01(ratio);
            }
        }

        // 그로기 중이면 그로기 바를 회색으로, 끝나면 원래 색으로 표시한다.
        public void SetEliteGroggyDraining(bool isDraining)
        {
            if (_elite == null || _elite.GroggyFill == null)
            {
                return;
            }

            // 처음 바꾸기 전의 색을 원래 색으로 기억한다
            if (!_elite.HasGroggyNormalColor)
            {
                _elite.GroggyNormalColor = _elite.GroggyFill.color;
                _elite.HasGroggyNormalColor = true;
            }

            _elite.GroggyFill.color = isDraining ? _elite.GroggyDrainingColor : _elite.GroggyNormalColor;
        }

        // ───────────── 미리보기 ─────────────

        // 프리팹의 교체 칸 버튼이 호출한다. 연출만 번갈아 재생하며 실제 교체가 아니다.
        public void PreviewToggleSwap()
        {
            if (!_previewSwapOnClick)
            {
                return;
            }

            ShowActiveCharacter(ActiveCharacter == HudCharacter.A ? HudCharacter.B : HudCharacter.A);
        }

        // ───────────── 내부 ─────────────

        private CharacterCard GetCard(HudCharacter character)
        {
            return character == HudCharacter.A ? _cardA : _cardB;
        }

        private bool TryGetSkill(int slotIndex, out SkillSlot slot)
        {
            if (_skills == null || slotIndex < 0 || slotIndex >= _skills.Length)
            {
                slot = null;

                return false;
            }

            slot = _skills[slotIndex];

            return slot != null;
        }

        private static void SetUseOrbit(SkillSlot slot, bool visible)
        {
            if (slot.UseOrbit == null)
            {
                return;
            }

            slot.UseOrbit.gameObject.SetActive(visible);
            if (!visible)
            {
                slot.UseOrbit.localRotation = Quaternion.identity;
            }
        }

        private static void UpdateUseOrbit(SkillSlot slot, float delta)
        {
            if (slot.UseOrbit != null)
            {
                slot.UseOrbit.Rotate(Vector3.forward, -UseOrbitDegreesPerSecond * delta, Space.Self);
            }
        }
        private static void SetAlpha(Graphic graphic, float alpha)
        {
            if (graphic == null)
            {
                return;
            }

            Color color = graphic.color;
            color.a = alpha;
            graphic.color = color;
        }

        private static void SetCooldownFill(Image cooldown, float ratio)
        {
            if (cooldown == null)
            {
                return;
            }

            cooldown.gameObject.SetActive(ratio > 0f);
            cooldown.fillAmount = ratio;
        }

        private void StopReadyBlink(SkillSlot slot)
        {
            if (slot.ReadyBlink != null)
            {
                StopCoroutine(slot.ReadyBlink);
                slot.ReadyBlink = null;
            }

            if (slot.Frame != null)
            {
                slot.Frame.rectTransform.localScale = Vector3.one;
            }
        }

        // 준비 완료: 테두리가 살짝 커졌다 돌아오며 몇 번 깜빡인다. 게임이 멈춰 있어도 재생된다.
        private IEnumerator BlinkReady(SkillSlot slot)
        {
            RectTransform frame = slot.Frame.rectTransform;
            float duration = ReadyBlinkCount * ReadyBlinkInterval * 2f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float wave = Mathf.PingPong(elapsed / ReadyBlinkInterval, 1f); // 0 → 1 → 0 반복
                SetAlpha(slot.Frame, Mathf.Lerp(ReadyBlinkLowAlpha, 1f, wave));
                frame.localScale = Vector3.one * Mathf.Lerp(ReadyFlashScale, 1f, t);

                yield return null;
            }

            SetAlpha(slot.Frame, FrameAlphaReady);
            frame.localScale = Vector3.one;
            slot.ReadyBlink = null;
        }
    }
}
