using UnityEngine;

// 총에 붙인 메시 이펙트(PSMeshRendererUpdater)를 평소에는 숨기고, 이 총에서 발사가 나갈 때만 잠깐 켠다.
// 일반 사격(PlayerAFire.Fired)은 자동으로 반응하고, 스킬의 레이저 같은 연출은 WeaponGlowEffect가 Pulse로 켠다.
// 켜고 꺼지는 속도는 PSMeshRendererUpdater의 Fade Time을 따른다. 이펙트 오브젝트(PSMeshRendererUpdater가 있는 오브젝트)에 붙인다.
[RequireComponent(typeof(PSMeshRendererUpdater))]
public class WeaponFireGlow : MonoBehaviour
{
    private enum Hand
    {
        Left,
        Right
    }

    [Label("이 총의 손", "이 이펙트가 붙은 총이 어느 손인지 (왼손 = 총구 0번, 오른손 = 1번)")]
    [SerializeField] private Hand _hand = Hand.Left;

    [Label("켜 두는 시간(초)", "발사가 한 번 나갈 때마다 이 시간 동안 켜 둔다. 연사하면 계속 켜져 있다")]
    [SerializeField, Min(0f)] private float _holdSeconds = 0.5f;

    private PSMeshRendererUpdater _effect;
    private PlayerAFire _fire;
    private float _holdUntil;
    private int _syncFrames;

    private int MuzzleIndex => _hand == Hand.Left ? 0 : 1;

    private void Awake()
    {
        _effect = GetComponent<PSMeshRendererUpdater>();
        _fire = transform.root.GetComponentInChildren<PlayerAFire>(true);
    }

    private void OnEnable()
    {
        if (_fire != null)
            _fire.Fired += OnFired;

        // PSMeshRendererUpdater는 켜질 때 투명도 0에서 시작해 켜짐으로 올라간다.
        // 투명도가 한 번 움직인 뒤(2프레임 뒤)에 끄는 상태로 바꿔야 평소에 확실히 숨겨진다.
        // (움직이지 않은 채 끄면 PSMeshRendererUpdater가 숨기는 갱신을 하지 않아 이펙트가 그대로 보인다)
        _holdUntil = 0f;
        _syncFrames = 2;
    }

    private void OnDisable()
    {
        if (_fire != null)
            _fire.Fired -= OnFired;
    }

    // 이 총에서 seconds초 동안 이펙트를 켠다
    public void Pulse(float seconds)
    {
        _holdUntil = Mathf.Max(_holdUntil, Time.time + seconds);

        if (_syncFrames <= 0)
            _effect.IsActive = true;
    }

    private void Update()
    {
        if (_syncFrames > 0)
        {
            _syncFrames--;

            if (_syncFrames == 0)
                _effect.IsActive = Time.time < _holdUntil;

            return;
        }

        if (_effect.IsActive && Time.time >= _holdUntil)
            _effect.IsActive = false;
    }

    private void OnFired(int muzzleIndex, Vector3 origin, Vector3 aimEnd)
    {
        if (muzzleIndex == MuzzleIndex)
            Pulse(_holdSeconds);
    }
}
