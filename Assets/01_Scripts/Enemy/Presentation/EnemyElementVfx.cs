using ElementObstacle;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 속성이 100에 도달해 준비 상태가 되면 그 속성의 Mesh Effect로 몸을 감싸고, 준비가 풀리면 서서히 끈다.
    /// 게이지 값은 읽지 않고 <see cref="EnemyElementGauge"/>의 준비·해제 신호만 구독한다.
    /// 이펙트는 실행 중에 몸 렌더러를 따라 만들고(<see cref="ElementMeshEffect"/>), 꺼지면 모두 지워 원래 모습으로 돌린다
    /// </summary>
    public class EnemyElementVfx : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private EnemyElementGauge _gauge;
        [SerializeField, Required, AssetsOnly] private ElementChargeLookData _look;
        [Tooltip("감쌀 몸 렌더러. 비워 두면 적 아래의 스킨드 메시를 모두 쓴다")]
        [SerializeField] private Renderer[] _targets;

        private readonly Slot[] _slots = { new(DamageElement.Lightning), new(DamageElement.Fire) };

        private sealed class Slot
        {
            public readonly DamageElement Element;
            public ElementMeshEffect Effect;
            public bool On;
            public float Time;
            // 꺼지기 시작한 순간의 밝기
            public float FadeFrom;

            public Slot(DamageElement element)
            {
                Element = element;
            }
        }

        private void Awake()
        {
            if (_gauge == null)
                _gauge = GetComponentInParent<EnemyElementGauge>();

            if (_targets == null || _targets.Length == 0)
                _targets = _gauge.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        }

        private void OnEnable()
        {
            _gauge.OnElementReady += OnElementReady;
            _gauge.OnElementCleared += OnElementCleared;

            // 켜지기 전에 이미 준비된 속성이 있으면 번쩍임 없이 바로 맞춰 둔다
            foreach (Slot slot in _slots)
            {
                if (_gauge.IsReady(slot.Element))
                    Show(slot, false);
            }
        }

        private void OnDisable()
        {
            _gauge.OnElementReady -= OnElementReady;
            _gauge.OnElementCleared -= OnElementCleared;

            foreach (Slot slot in _slots)
                Clear(slot);
        }

        private void Update()
        {
            foreach (Slot slot in _slots)
            {
                if (slot.Effect == null)
                    continue;

                slot.Time += Time.deltaTime;
                float opacity = slot.On ? OnOpacity(slot) : OffOpacity(slot);

                if (!slot.On && opacity <= 0f)
                {
                    Clear(slot);
                    continue;
                }

                slot.Effect.SetOpacity(opacity);
            }
        }

        private void OnElementReady(DamageElement element)
        {
            Slot slot = Find(element);

            if (slot != null)
                Show(slot, true);
        }

        private void OnElementCleared(DamageElement element)
        {
            Slot slot = Find(element);

            if (slot == null || slot.Effect == null || !slot.On)
                return;

            slot.FadeFrom = OnOpacity(slot);
            slot.On = false;
            slot.Time = 0f;
        }

        private void Show(Slot slot, bool flash)
        {
            ElementChargeLookData.Look look = _look != null ? _look.Get(slot.Element) : null;

            if (look == null || look.Prefab == null)
                return;

            if (slot.Effect == null)
            {
                slot.Effect = new ElementMeshEffect(_targets, look.Prefab, look.Configure);
                slot.Effect.ScaleColors(look.ColorScale);
            }

            slot.On = true;
            // 번쩍임 없이 켤 때는 유지 구간부터 시작한다
            slot.Time = flash ? 0f : _look.FlashIn + _look.Settle;
            slot.Effect.SetOpacity(OnOpacity(slot));
        }

        // 켜진 뒤: 0 → 1로 번쩍였다가 유지 밝기로 내려온다
        private float OnOpacity(Slot slot)
        {
            float steady = _look.Get(slot.Element).Opacity;

            if (slot.Time < _look.FlashIn)
                return slot.Time / _look.FlashIn;

            float settle = slot.Time - _look.FlashIn;
            return settle < _look.Settle ? Mathf.Lerp(1f, steady, settle / _look.Settle) : steady;
        }

        private float OffOpacity(Slot slot)
        {
            return _look.FadeOut <= 0f ? 0f : slot.FadeFrom * (1f - slot.Time / _look.FadeOut);
        }

        private static void Clear(Slot slot)
        {
            slot.Effect?.Dispose();
            slot.Effect = null;
            slot.On = false;
        }

        private Slot Find(DamageElement element)
        {
            foreach (Slot slot in _slots)
            {
                if (slot.Element == element)
                    return slot;
            }

            return null;
        }

        // 인스펙터 확인용: 게이지와 상관없이 효과를 켜고 끈다. 게이지 상태는 바꾸지 않으므로 다음 신호가 오면 신호 기준으로 다시 맞춰진다
        [ButtonGroup("EffectTest"), Button("불 효과 켜기/끄기")]
        private void ToggleFireEffect()
        {
            Toggle(DamageElement.Fire);
        }

        [ButtonGroup("EffectTest"), Button("번개 효과 켜기/끄기")]
        private void ToggleLightningEffect()
        {
            Toggle(DamageElement.Lightning);
        }

        private void Toggle(DamageElement element)
        {
            if (!Application.isPlaying)
                return;

            Slot slot = Find(element);

            if (slot.On)
                OnElementCleared(element);
            else
                Show(slot, true);
        }
    }
}
